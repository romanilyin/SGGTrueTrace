#include "AnalyticLightRIS.cginc"
StructuredBuffer<uint4> Cases : register(t0);
StructuredBuffer<float2> Candidates : register(t1);
struct Result { float4 weightsAndIndices; float4 sumsAndSelected; };
RWStructuredBuffer<Result> Results : register(u0);
[numthreads(64,1,1)]
void Main(uint3 id : SV_DispatchThreadID)
{
    uint count, stride; Cases.GetDimensions(count, stride);
    if (id.x >= count) return;
    uint4 c = Cases[id.x]; // offset, M, N, flags
    float oldSum=0, newSum=0, oldHat=0, newHat=0;
    int oi=-1, ni=-1;
    float oldWeight=0, newWeight=0;
    if (c.y == 1) {
        oldSum = newSum = oldHat = newHat = Candidates[c.x].x;
        oi=ni=0; oldWeight=newWeight=(float)c.z;
    } else {
        for (uint j=0; j<c.y; ++j) {
            float2 v=Candidates[c.x+j];
            oldSum += v.x; newSum += v.x;
            if(v.y < v.x * rcp(oldSum)) {oldHat=v.x; oi=(int)j;}
            if(v.y < TTAnalyticRISSelectionProbability(v.x,newSum)) {newHat=v.x; ni=(int)j;}
        }
        oldWeight = (oldSum / max((float)c.y * oldHat, 0.000001f)) * (float)c.z;
        newWeight = TTAnalyticRISUniformWeight(newSum,newHat,(int)c.y,(int)c.z);
    }
    Result o;
    o.weightsAndIndices=float4(oldWeight,newWeight,(float)oi,(float)ni);
    o.sumsAndSelected=float4(oldSum,newSum,oldHat,newHat);
    Results[id.x]=o;
}
