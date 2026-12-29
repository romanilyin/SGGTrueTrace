#include <Windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <wrl/client.h>
#include <vector>
#include <array>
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
#include <string>
using Microsoft::WRL::ComPtr;
struct V{float x,y,z;};
struct Case{V direction;float softness;V albedo;float metallic;V view;float roughness;V light;float weight;V position;uint32_t flags;};
struct F4{float x,y,z,w;};
struct Result{F4 matched,reference,original,wiPdf,proposal;};
static_assert(sizeof(Case)==80&&sizeof(Result)==80,"GPU ABI");
void check(bool v,const char* s){if(!v)throw std::runtime_error(s);}
constexpr double Pi=3.14159265358979323846;
float dotf(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}
V unit(V a){float d=std::sqrt(dotf(a,a));return {a.x/d,a.y/d,a.z/d};}
bool valid(V a){float d=dotf(a,a);return std::isfinite(a.x)&&std::isfinite(a.y)&&std::isfinite(a.z)&&std::isfinite(d)&&d>=.5f&&d<=1.5f;}
bool enabled(const Case& c){return (c.flags&1)&&(c.flags&2)&&c.softness==0&&!(c.flags&4);}
std::array<double,3> raw(const Case& c,V wi){
 // Independent double reference for the already qualified metallic BRDF. The
 // hard directional factor is applied outside this function, as in URP lighting.
 if(c.view.y<=0||wi.y<=0)return {};
 double hx=c.view.x+wi.x,hy=c.view.y+wi.y,hz=c.view.z+wi.z;
 double len=std::sqrt(hx*hx+hy*hy+hz*hz);
 if(!(len>0))return {};
 hx/=len;hy/=len;hz/=len;
 double rough=std::clamp(double(c.roughness),0.,1.);double a=std::max(rough*rough,.0078125);
 double a2=std::max(a*a,.00006103515625),noh=std::clamp(hy,0.,1.),loh=std::clamp(wi.x*hx+wi.y*hy+wi.z*hz,0.,1.);
 double d=noh*noh*(a2-1)+1.00001;
 double spec=a2/(d*d*std::max(.1,loh*loh)*(4*a+2));
 double m=std::clamp(double(c.metallic),0.,1.);
 auto channel=[&](double color){return (color*.96*(1-m)+(.04*(1-m)+color*m)*spec)*wi.y;};
 return {channel(c.albedo.x),channel(c.albedo.y),channel(c.albedo.z)};
}
std::vector<Case> makeInputs(){
 std::vector<Case> rows;
 const V directions[]={{0,1,0},{.6f,.8f,0},{-.8f,.6f,0},{0,.001f,.9999995f},{0,0,1},{0,-1,0},{.3f,.4f,.8660254f}};
 const V views[]={{0,1,0},{.6f,.8f,0},{-.8f,.6f,0}};
 const V colors[]={{.18f,.18f,.18f},{.9f,.2f,.05f},{.04f,.6f,.8f}};
 const V positions[]={{0,0,0},{1234.5f,-4096.25f,789.25f},{1e6f,1e6f,1e6f},{16777216.f,-16777216.f,16777216.f}};
 const V lights[]={{1,1,1},{12,.3f,4},{1e-9f,2e-9f,3e-9f}};
 for(auto direction:directions)for(auto view:views)for(auto albedo:colors)for(float metal:{0.f,.3f,1.f})
 for(float rough:{0.f,.1f,.25f,.5f,.75f,1.f})for(auto pos:positions)for(auto light:lights)
 rows.push_back({direction,0,albedo,metal,view,rough,light,3,pos,3});
 // Context/fallback controls; positive eligible inputs always tested separately.
 for(uint32_t flags:{0u,1u,2u,3u,7u})for(float soft:{0.f,.01f,2.f})
 rows.push_back({{.6f,.8f,0},soft,{.5f,.2f,.1f},.2f,{0,1,0},.5f,{1,2,3},1,{0,0,0},flags});
 float nan=std::numeric_limits<float>::quiet_NaN(),inf=std::numeric_limits<float>::infinity();
 for(V d:std::array<V,5>{{{0,0,0},{1e-20f,0,0},{2,0,0},{nan,1,0},{inf,1,0}}})
 rows.push_back({d,0,{.5f,.2f,.1f},.2f,{0,1,0},.5f,{1,2,3},1,{0,0,0},3});
 return rows;
}
Result model(const Case& c){
 Result r{};r.matched.w=enabled(c);r.reference.w=valid(c.direction);
 if(!valid(c.direction))return r;
 V oldOffset={(c.position.x+c.direction.x)-c.position.x,(c.position.y+c.direction.y)-c.position.y,(c.position.z+c.direction.z)-c.position.z};
 float d2=dotf(oldOffset,oldOffset);
 if(d2>0&&std::isfinite(d2)){
   V oldWi=unit(oldOffset);float geom=std::abs(dotf(oldWi,c.direction))/d2;
   if(geom>0){auto q=raw(c,oldWi);std::array<float,3> dst{},light{c.light.x,c.light.y,c.light.z};
     for(int i=0;i<3;i++)dst[i]=(float)(q[i]*light[i]*c.weight*geom/(Pi*Pi));r.original={dst[0],dst[1],dst[2],1};}
 }
 if(!enabled(c)){r.matched.x=r.original.x;r.matched.y=r.original.y;r.matched.z=r.original.z;return r;}
 V wi=unit(c.direction);auto q=raw(c,wi);r.wiPdf={wi.x,wi.y,wi.z,1};
 std::array<float,3> light{c.light.x,c.light.y,c.light.z},a{},b{};
 for(int i=0;i<3;i++){float transport=(float)(q[i]/Pi);float radiance=light[i]*(float)Pi;a[i]=radiance*transport*c.weight;b[i]=(float)(q[i]*light[i]*c.weight);} r.matched={a[0],a[1],a[2],1};r.reference={b[0],b[1],b[2],1};
 float lum=c.light.x*.2126f+c.light.y*.7152f+c.light.z*.0722f;
 r.proposal={wi.y>0?lum/12.f:0,lum,0,0};return r;
}
double rel(double a,double b){return std::abs(a-b)/std::max({std::abs(a),std::abs(b),1e-30});}
void oracle(const std::vector<Case>& rows,const std::vector<Result>& results,bool native){
 size_t matched=0,invalid=0,fallback=0,support=0,lostDirection=0,originCount=0;double maxIdentity=0,maxReference=0,oldSum=0,newSum=0;
 for(size_t i=0;i<rows.size();i++){
   const auto& c=rows[i];const auto& r=results[i];const auto expected=model(c);
   check(r.matched.w==expected.matched.w&&r.reference.w==expected.reference.w,"eligibility or invalid direction mismatch");
   if(!valid(c.direction)){check(r.matched.x==0&&r.matched.y==0&&r.matched.z==0&&r.proposal.x==0,"invalid direction not fail closed");invalid++;continue;}
   if(!enabled(c)){fallback++;check(r.matched.x==r.original.x&&r.matched.y==r.original.y&&r.matched.z==r.original.z,"fallback algebra changed");continue;}
   matched++;
   check(r.wiPdf.w==1,"delta PDF mass");
   check(rel(r.wiPdf.x,expected.wiPdf.x)<2e-6&&rel(r.wiPdf.y,expected.wiPdf.y)<2e-6&&rel(r.wiPdf.z,expected.wiPdf.z)<2e-6,"exact source direction");
   check(rel(r.proposal.x,expected.proposal.x)<2e-6,"matched proposal hemisphere");
   std::array<float,3> a{r.matched.x,r.matched.y,r.matched.z},b{r.reference.x,r.reference.y,r.reference.z},ref{expected.reference.x,expected.reference.y,expected.reference.z};
   for(int j=0;j<3;j++){
      check(std::isfinite(a[j])&&std::isfinite(b[j]),"nonfinite output");
      maxIdentity=std::max(maxIdentity,rel(a[j],b[j]));
      maxReference=std::max(maxReference,rel(a[j],ref[j]));
      check(rel(a[j],b[j])<3e-6,"source/transport scaling mismatch");
      // Reference helper uses float arithmetic; very sharp normal-incidence
      // specular is sensitive to rounding/fused operations. Report actual error.
      check(rel(a[j],ref[j])<.015,"independent double BRDF mismatch");
      if(a[j]>0){check(r.proposal.x>0,"positive direct response missing proposal support");support++;}
   }
   if(c.position.x==0&&c.direction.y>0&&r.original.w){oldSum+=r.original.x;newSum+=r.reference.x;originCount++;}
   if(!r.original.w)lostDirection++;
 }
 check(matched>10000&&invalid==5&&fallback==14&&support>10000&&originCount>1000&&lostDirection>1000,"coverage too low");
 std::cout<<(native?"GPU":"CPU")<<" PASS rows="<<rows.size()<<" matched="<<matched<<" invalid="<<invalid<<" fallback="<<fallback<<" positiveChannels="<<support<<" oldDirectionLost="<<lostDirection<<" originRows="<<originCount<<"\n";
 std::cout<<std::setprecision(10)<<"maxIdentityRel="<<maxIdentity<<" maxDoubleReferenceRel="<<maxReference<<" ordinaryOriginOld/Reference="<<oldSum/newSum<<"\n";
}
// Exact enumeration of a mixed uniform proposal reservoir for two draws. The
// sample positions/targets are provided; no empirical image or speed claim.
void risOracle(){
 const std::array<double,3> f{2.8,.04,0.0},h{.7,.02,0.0};
 double expected=f[0]+f[1],result=0;
 for(unsigned i=0;i<3;i++)for(unsigned j=0;j<3;j++){
   double sum=h[i]+h[j];if(sum<=0)continue;
   for(unsigned k:{i,j})if(h[k]>0)result+=(1.0/9)*(h[k]/sum)*(sum*3/2/h[k])*f[k];
 }
 check(std::abs(result-expected)<1e-12,"RIS enumeration");
 std::cout<<"Uniform mixed-light RIS M2 exact expectation="<<result<<" expected="<<expected<<"\n";
}
void hr(HRESULT x,const char* s){if(FAILED(x)){std::cerr<<s<<" HRESULT=0x"<<std::hex<<(unsigned)x<<"\n";throw std::runtime_error(s);}}
template<class T>std::vector<T> load(const char* path){std::ifstream f(path,std::ios::binary|std::ios::ate);check((bool)f,"shader open");auto n=f.tellg();check(n>0&&n%sizeof(T)==0,"file size");std::vector<T> data((size_t)n/sizeof(T));f.seekg(0);f.read((char*)data.data(),n);check((bool)f,"file read");return data;}
template<class T>ComPtr<ID3D11Buffer> buffer(ID3D11Device* d,const std::vector<T>& data,UINT flags){
 D3D11_BUFFER_DESC b{};b.ByteWidth=(UINT)(data.size()*sizeof(T));b.Usage=D3D11_USAGE_DEFAULT;b.BindFlags=flags;b.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;b.StructureByteStride=sizeof(T);D3D11_SUBRESOURCE_DATA sub{};sub.pSysMem=data.data();ComPtr<ID3D11Buffer> buf;hr(d->CreateBuffer(&b,flags&D3D11_BIND_UNORDERED_ACCESS?nullptr:&sub,&buf),"CreateBuffer");return buf;
}
std::vector<Result> gpu(const std::vector<Case>& rows,const char* shaderPath,const char* out){
 auto start=std::chrono::steady_clock::now();ComPtr<ID3D11Device>d;ComPtr<ID3D11DeviceContext> ctx;D3D_FEATURE_LEVEL requested=D3D_FEATURE_LEVEL_11_0,actual{};
 hr(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&requested,1,D3D11_SDK_VERSION,&d,&actual,&ctx),"D3D11CreateDevice hardware");
 ComPtr<IDXGIDevice> dx;hr(d.As(&dx),"IDXGIDevice");ComPtr<IDXGIAdapter> adapter;hr(dx->GetAdapter(&adapter),"GetAdapter");DXGI_ADAPTER_DESC desc{};hr(adapter->GetDesc(&desc),"GetDesc");std::wcout<<L"Adapter="<<desc.Description<<L"\n";
 auto blob=load<uint8_t>(shaderPath);ComPtr<ID3D11ComputeShader> cs;hr(d->CreateComputeShader(blob.data(),blob.size(),nullptr,&cs),"CreateComputeShader");
 std::vector<Result> r(rows.size());auto in=buffer(d.Get(),rows,D3D11_BIND_SHADER_RESOURCE);auto outb=buffer(d.Get(),r,D3D11_BIND_UNORDERED_ACCESS);
 D3D11_SHADER_RESOURCE_VIEW_DESC s{};s.Format=DXGI_FORMAT_UNKNOWN;s.ViewDimension=D3D11_SRV_DIMENSION_BUFFER;s.Buffer.NumElements=(UINT)rows.size();ComPtr<ID3D11ShaderResourceView> srv;hr(d->CreateShaderResourceView(in.Get(),&s,&srv),"CreateSRV");
 D3D11_UNORDERED_ACCESS_VIEW_DESC ud{};ud.Format=DXGI_FORMAT_UNKNOWN;ud.ViewDimension=D3D11_UAV_DIMENSION_BUFFER;ud.Buffer.NumElements=(UINT)r.size();ComPtr<ID3D11UnorderedAccessView> uv;hr(d->CreateUnorderedAccessView(outb.Get(),&ud,&uv),"CreateUAV");
 ID3D11ShaderResourceView* srvs[]={srv.Get()};ID3D11UnorderedAccessView* uavs[]={uv.Get()};ctx->CSSetShader(cs.Get(),nullptr,0);ctx->CSSetShaderResources(0,1,srvs);ctx->CSSetUnorderedAccessViews(0,1,uavs,nullptr);ctx->Dispatch((UINT)((r.size()+63)/64),1,1);
 ID3D11ShaderResourceView* noSrvs[]={nullptr};ID3D11UnorderedAccessView* noUavs[]={nullptr};ctx->CSSetShaderResources(0,1,noSrvs);ctx->CSSetUnorderedAccessViews(0,1,noUavs,nullptr);ctx->CSSetShader(nullptr,nullptr,0);
 D3D11_BUFFER_DESC bd{};bd.ByteWidth=(UINT)(r.size()*sizeof(Result));bd.Usage=D3D11_USAGE_STAGING;bd.CPUAccessFlags=D3D11_CPU_ACCESS_READ;ComPtr<ID3D11Buffer> stage;hr(d->CreateBuffer(&bd,nullptr,&stage),"Create staging");ctx->CopyResource(stage.Get(),outb.Get());D3D11_MAPPED_SUBRESOURCE map{};hr(ctx->Map(stage.Get(),0,D3D11_MAP_READ,0,&map),"Map readback");std::memcpy(r.data(),map.pData,r.size()*sizeof(Result));ctx->Unmap(stage.Get(),0);
 std::ofstream f(out,std::ios::binary);check((bool)f,"write gpu receipt");f.write((const char*)r.data(),r.size()*sizeof(Result));check((bool)f,"write gpu data");
 std::cout<<"Native device+dispatch+readback elapsed ms "<<std::chrono::duration<double,std::milli>(std::chrono::steady_clock::now()-start).count()<<"\n";
 return r;
}
int main(int argc,char**argv){
 try{auto rows=makeInputs();std::vector<Result> cpu;for(auto& c:rows)cpu.push_back(model(c));oracle(rows,cpu,false);risOracle();
 if(argc==4&&std::string(argv[1])=="--gpu"){auto r=gpu(rows,argv[2],argv[3]);oracle(rows,r,true);}else check(argc==2&&std::string(argv[1])=="--cpu","use --cpu or --gpu <shader> <receipt>");
 return 0;}catch(const std::exception&e){std::cerr<<"FAIL "<<e.what()<<"\n";return 1;}
}
