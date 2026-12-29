#include <Windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <wrl/client.h>
#include <array>
#include <vector>
#include <cstdint>
#include <cstring>
#include <cmath>
#include <limits>
#include <algorithm>
#include <fstream>
#include <iostream>
#include <iomanip>
#include <chrono>
#include <stdexcept>
#include <numeric>
#include <string>
using Microsoft::WRL::ComPtr;
struct Case{uint32_t off,m,n,flags;};
struct Cand{float h,u;};
struct Result{float oldW,newW,oi,ni,oldSum,newSum,oldHat,newHat;};
static_assert(sizeof(Case)==16 && sizeof(Cand)==8 && sizeof(Result)==32,"ABI");
struct RNG{uint32_t s;double draw(){s=s*1664525u+1013904223u;return (double(s)+.5)/4294967296.0;}};
struct Cases{std::vector<Case> rows;std::vector<Cand> cand;std::vector<double> scale;std::vector<unsigned> variant;void append(unsigned n,const std::vector<Cand>&x,double s=1,unsigned flags=0,unsigned v=0){rows.push_back({uint32_t(cand.size()),uint32_t(x.size()),n,flags});cand.insert(cand.end(),x.begin(),x.end());scale.push_back(s);variant.push_back(v);}};
void check(bool v,const char* s){if(!v)throw std::runtime_error(s);}
float oldProbability(float p,float sum){return p*(1.f/sum);}
float newProbability(float p,float sum){if(sum>=1e-20f)return p*(1.f/sum);if(!(p>0)||!(sum>0))return 0;return (p*18446744073709551616.f)*(1.f/(sum*18446744073709551616.f));}
float oldWeight(float sum,float selected,int count,int n){return (sum/std::max((float)count*selected,0.000001f))*(float)n;}
float newWeight(float sum,float selected,int count,int n){if(!(selected>0)||!(sum>0)||!std::isfinite(selected)||!std::isfinite(sum)||count<=0||n<=0)return 0;float denom=(float)count*selected;if(denom<1e-20f){sum*=18446744073709551616.f;denom*=18446744073709551616.f;}float w=(sum/denom)*(float)n;return std::isfinite(w)?w:0;}
Result model(const Cases& all,size_t i,float* minGap=nullptr){
 auto c=all.rows[i]; Result z{}; z.oi=z.ni=-1;
 float gap=1;
 if(c.m==1){z.oldW=z.newW=(float)c.n;z.oi=z.ni=0;z.oldSum=z.newSum=z.oldHat=z.newHat=all.cand[c.off].h;}
 else{
 for(unsigned j=0;j<c.m;j++){
   auto x=all.cand[c.off+j];z.oldSum+=x.h;z.newSum+=x.h;
   float a=oldProbability(x.h,z.oldSum),b=newProbability(x.h,z.newSum);
   if(std::isfinite(a))gap=std::min(gap,std::abs(x.u-a));if(std::isfinite(b))gap=std::min(gap,std::abs(x.u-b));
   if(x.u<a){z.oldHat=x.h;z.oi=(float)j;}if(x.u<b){z.newHat=x.h;z.ni=(float)j;}
 }
 z.oldW=oldWeight(z.oldSum,z.oldHat,c.m,c.n);z.newW=newWeight(z.newSum,z.newHat,c.m,c.n);
 }
 if(minGap)*minGap=gap;return z;
}
Cases makeInputs(){
 Cases a;const unsigned counts[]={1,16,128,1500};const unsigned proposals[]={1,6,13};const double scales[]={1,1e-3,1e-6,1e-9,1e-18,1e-25,1e-31};
 // Identical light-target/RNG cases at every radiance scale. Scalar point-light target p_hat.
 for(unsigned n:counts)for(unsigned m:proposals)for(double s:scales){RNG rng{123+n};for(unsigned trial=0;trial<512;trial++){std::vector<Cand> row;for(unsigned i=0;i<m;i++){double present=rng.draw()>.2?1:0;double v=std::pow(10.,4*rng.draw()-2)/(1+100*rng.draw());float p=(float)(present*v);row.push_back({(float)(p*s),(float)rng.draw()});}a.append(n,row,s);}}
 // Adversarial finite/invalid cases and deliberate rare selection. None rely on visual exposure.
 const float minNormal=std::numeric_limits<float>::min(),mx=std::numeric_limits<float>::max(),nan=std::numeric_limits<float>::quiet_NaN(),inf=std::numeric_limits<float>::infinity();
 a.append(1500,std::vector<Cand>(13,{0,.3f}),1,0,1);
 a.append(1500,std::vector<Cand>(13,{1e-9f,.3f}),1,0,2);
 a.append(1500,std::vector<Cand>(13,{minNormal,.3f}),1,0,3);
 a.append(1500,{{1.f,0.f},{1e-24f,0.f}},1,0,4); // extremely improbable but forced later replacement
 a.append(1500,{{1e-24f,0.f},{1.f,.9f}},1,0,5);
 a.append(1500,{{1.f,0.f},{nan,.9f}},1,1,6);
 a.append(1500,{{1.f,0.f},{inf,.9f}},1,1,7);
 a.append(1500,{{mx,0.f},{mx,0.f}},1,1,8);
 a.append(1500,{{1e17f,0.f},{1e-19f,0.f}},1,1,9); // outside representable float weight; fail closed
 a.append(1500,{{0.f,0.f},{1e-9f,0.f}},1,0,10);
 return a;
}
bool approx(float a,float b,float eps=2e-6f){if(a==b)return true;if(!std::isfinite(a)||!std::isfinite(b))return false;return std::abs((double)a-b)<=eps*std::max({std::abs((double)a),std::abs((double)b),1e-37});}
void oracle(const Cases& a,const std::vector<Result>& results,bool native){
 size_t normal=0,ambiguous=0,finite=0,exactSameIndices=0;double maxRelative=0,oldLow=0,newLow=0,expectedLow=0;
 for(size_t i=0;i<a.rows.size();i++){auto c=a.rows[i];auto r=results[i];float gap=1;auto ref=model(a,i,&gap);check(std::isfinite(r.newW),"new weight nonfinite");if(c.flags){check(r.newW==0,"invalid reservoir not closed");continue;}
 ++finite;
 if(r.ni==ref.ni)exactSameIndices++;else{check(native&&gap<2e-6,"selection mismatch outside GPU rounding neighborhood");++ambiguous;}
 check(approx(r.newSum,ref.newSum),"sum mismatch");
 if(r.ni>=0){check(r.ni==(int)r.ni&&r.ni<c.m,"index invalid");check(r.newHat==a.cand[c.off+(unsigned)r.ni].h,"selected target mismatch");}
 else check(r.newHat==0,"unselected target nonzero");
 if(c.m==1){check(r.newW==(float)c.n&&r.oldW==r.newW,"single draw changed");continue;}
 if((float)c.m*r.newHat>=1e-6f&&r.oi==r.ni){++normal;check(r.oldW==r.newW,"ordinary-domain bit equality failed");}
 if(r.newSum==0){check(r.newW==0&&r.ni<0,"zero reservoir invalid");continue;}
 check(r.ni>=0&&r.newHat>0,"positive reservoir no selected candidate");
 double expected=(double)r.newSum/c.m*c.n, actual=(double)r.newW*r.newHat;
 double error=std::abs(actual/expected-1);maxRelative=std::max(maxRelative,error);
 check(error<2e-6,"finite estimator not equal to uniform RIS oracle");
 if(c.n==1500&&c.m==13&&a.scale[i]==1e-9&&a.variant[i]==0){expectedLow+=expected;oldLow+=(double)r.oldW*r.oldHat;newLow+=actual;}
 if(i<43008&&a.scale[i]!=1){size_t group=(i/3584)*3584,control=group+i%512;auto ctrl=model(a,control);check(r.ni==ctrl.ni||(native&&gap<2e-6),"scale-invariant selected index mismatch");}
 }
 check(finite>=43008&&normal>10000&&maxRelative<2e-6&&expectedLow>0,"coverage insufficient");
 std::cout<<(native?"GPU":"CPU")<<" PASS rows="<<a.rows.size()<<" finite="<<finite<<" ordinaryBitExact="<<normal<<" exactIndices="<<exactSameIndices<<" roundingAmbiguous="<<ambiguous<<" maxRel="<<std::setprecision(10)<<maxRelative<<"\n";
 std::cout<<"Dim1500_M13_scale1e-9 old/expected="<<oldLow/expectedLow<<" new/expected="<<newLow/expectedLow<<"\n";
}
void hr(HRESULT x,const char* s){if(FAILED(x)){std::cerr<<s<<" HRESULT=0x"<<std::hex<<(unsigned)x<<"\n";throw std::runtime_error(s);}}
template<class T>std::vector<T> load(const char* path){std::ifstream f(path,std::ios::binary|std::ios::ate);check((bool)f,"shader open");auto n=f.tellg();check(n>0&&n%sizeof(T)==0,"file size");std::vector<T> data((size_t)n/sizeof(T));f.seekg(0);f.read((char*)data.data(),n);check((bool)f,"file read");return data;}
template<class T>ComPtr<ID3D11Buffer> buffer(ID3D11Device* d,const std::vector<T>& data,UINT flags){
 D3D11_BUFFER_DESC b{};b.ByteWidth=(UINT)(data.size()*sizeof(T));b.Usage=D3D11_USAGE_DEFAULT;b.BindFlags=flags;b.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;b.StructureByteStride=sizeof(T);D3D11_SUBRESOURCE_DATA sub{};sub.pSysMem=data.data();ComPtr<ID3D11Buffer> buf;hr(d->CreateBuffer(&b,flags&D3D11_BIND_UNORDERED_ACCESS?nullptr:&sub,&buf),"CreateBuffer");return buf;
}
template<class T>ComPtr<ID3D11ShaderResourceView> makeSRV(ID3D11Device* d,ID3D11Buffer* b,const std::vector<T>& data){
 D3D11_SHADER_RESOURCE_VIEW_DESC s{};s.Format=DXGI_FORMAT_UNKNOWN;s.ViewDimension=D3D11_SRV_DIMENSION_BUFFER;s.Buffer.NumElements=(UINT)data.size();ComPtr<ID3D11ShaderResourceView> v;hr(d->CreateShaderResourceView(b,&s,&v),"CreateSRV");return v;
}
std::vector<Result> gpu(const Cases& a,const char* shaderPath,const char* out){
 auto start=std::chrono::steady_clock::now();ComPtr<ID3D11Device>d;ComPtr<ID3D11DeviceContext> ctx;D3D_FEATURE_LEVEL requested=D3D_FEATURE_LEVEL_11_0,actual{};
 hr(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&requested,1,D3D11_SDK_VERSION,&d,&actual,&ctx),"D3D11CreateDevice hardware");
 ComPtr<IDXGIDevice> dx;hr(d.As(&dx),"IDXGIDevice");ComPtr<IDXGIAdapter> adapter;hr(dx->GetAdapter(&adapter),"GetAdapter");DXGI_ADAPTER_DESC desc{};hr(adapter->GetDesc(&desc),"GetDesc");std::wcout<<L"Adapter="<<desc.Description<<L"\n";
 auto blob=load<uint8_t>(shaderPath);ComPtr<ID3D11ComputeShader> cs;hr(d->CreateComputeShader(blob.data(),blob.size(),nullptr,&cs),"CreateComputeShader");
 std::vector<Result> r(a.rows.size());auto rows=buffer(d.Get(),a.rows,D3D11_BIND_SHADER_RESOURCE);auto c=buffer(d.Get(),a.cand,D3D11_BIND_SHADER_RESOURCE);auto outb=buffer(d.Get(),r,D3D11_BIND_UNORDERED_ACCESS);
 auto rsv=makeSRV(d.Get(),rows.Get(),a.rows);auto csv=makeSRV(d.Get(),c.Get(),a.cand);
 D3D11_UNORDERED_ACCESS_VIEW_DESC ud{};ud.Format=DXGI_FORMAT_UNKNOWN;ud.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;ud.Buffer.NumElements=(UINT)r.size();ComPtr<ID3D11UnorderedAccessView> uv;hr(d->CreateUnorderedAccessView(outb.Get(),&ud,&uv),"CreateUAV");
 ID3D11ShaderResourceView* srvs[]={rsv.Get(),csv.Get()};ID3D11UnorderedAccessView* uavs[]={uv.Get()};ctx->CSSetShader(cs.Get(),nullptr,0);ctx->CSSetShaderResources(0,2,srvs);ctx->CSSetUnorderedAccessViews(0,1,uavs,nullptr);ctx->Dispatch((UINT)((r.size()+63)/64),1,1);
 ID3D11ShaderResourceView* noSrvs[]={nullptr,nullptr};ID3D11UnorderedAccessView* noUavs[]={nullptr};ctx->CSSetShaderResources(0,2,noSrvs);ctx->CSSetUnorderedAccessViews(0,1,noUavs,nullptr);ctx->CSSetShader(nullptr,nullptr,0);
 D3D11_BUFFER_DESC bd{};bd.ByteWidth=(UINT)(r.size()*sizeof(Result));bd.Usage=D3D11_USAGE_STAGING;bd.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ComPtr<ID3D11Buffer> stage;hr(d->CreateBuffer(&bd,nullptr,&stage),"Create staging");ctx->CopyResource(stage.Get(),outb.Get());D3D11_MAPPED_SUBRESOURCE map{};hr(ctx->Map(stage.Get(),0,D3D11_MAP_READ,0,&map),"Map readback");std::memcpy(r.data(),map.pData,r.size()*sizeof(Result));ctx->Unmap(stage.Get(),0);
 std::ofstream f(out,std::ios::binary);check((bool)f,"write gpu receipt");f.write((const char*)r.data(),r.size()*sizeof(Result));check((bool)f,"write gpu data");
 std::cout<<"Native device+dispatch+readback elapsed ms "<<std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-start).count()<<"\n";
 return r;
}
int main(int argc,char**argv){
 try{auto a=makeInputs();std::vector<Result> cpu;cpu.reserve(a.rows.size());for(size_t i=0;i<a.rows.size();i++)cpu.push_back(model(a,i));oracle(a,cpu,false);
 if(argc==4&&std::string(argv[1])=="--gpu"){auto r=gpu(a,argv[2],argv[3]);oracle(a,r,true);}else check(argc==2&&std::string(argv[1])=="--cpu","use --cpu or --gpu <shader> <receipt>");
 return 0;}catch(const std::exception&e){std::cerr<<"FAIL "<<e.what()<<"\n";return 1;}
}
