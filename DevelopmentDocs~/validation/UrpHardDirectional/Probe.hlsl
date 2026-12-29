#include "UrpHardDirectional.cginc"
#include "UrpLitOpaqueMetallic.cginc"

struct Case
{
    float3 direction; float softness;
    float3 albedo; float metallic;
    float3 view; float roughness;
    float3 light; float weight;
    float3 position; uint flags;
};
struct Result
{
    float4 matched; // RGB direct response, eligibility
    float4 reference; // direct RGB reference, valid direction
    float4 original; // prior tagged directional response, valid old offset
    float4 wiPdf; // matched direction and conditional delta mass
    float4 proposal; // p_hat, packed luminance, reserved, reserved
};
StructuredBuffer<Case> Input : register(t0);
RWStructuredBuffer<Result> Output : register(u0);

[numthreads(64,1,1)]
void Main(uint3 id : SV_DispatchThreadID)
{
    uint count,stride;
    Input.GetDimensions(count,stride);
    if(id.x>=count)return;
    Case c=Input[id.x];
    Result r=(Result)0;
    bool enabled=TTUrpHardDirectionalEnabled((c.flags&1)!=0,(c.flags&2)!=0,c.softness,(c.flags&4)!=0);
    float3 wi;
    bool valid=TTUrpHardDirectionalDirection(c.direction,wi);
    r.matched.w=enabled?1.0f:0.0f;
    r.reference.w=valid?1.0f:0.0f;
    if(valid)
    {
        // Old directional source expression, including finite-position reconstruction.
        // Control only: native material BSDF and existing point NEE are not emulated.
        precise float3 oldOffset=(c.position+c.direction)-c.position;
        float oldD2=dot(oldOffset,oldOffset);
        if(oldD2>0.0f&&isfinite(oldD2))
        {
            float3 oldWi=oldOffset/sqrt(oldD2);
            float oldGeom=abs(dot(oldWi,-c.direction))/oldD2;
            if(oldGeom>0.0f)
            {
                r.original.xyz=(c.light/3.14159265359f)*TTUrpLitTransportFCos(c.albedo,c.metallic,c.roughness,c.view,oldWi)*oldGeom*c.weight;
                r.original.w=1.0f;
            }
        }
        if(enabled)
        {
            float pdf=TTUrpHardDirectionalPdf();
            r.wiPdf=float4(wi,pdf);
            float3 transport=TTUrpLitTransportFCos(c.albedo,c.metallic,c.roughness,c.view,wi);
            r.matched.xyz=(TTUrpHardDirectionalRadiance(c.light)*transport)/pdf*c.weight;
            // Direct-light reference: existing validated raw URP response times
            // packed light color, with no inverse-square or emitter cosine.
            r.reference.xyz=TTUrpLitEvaluateFCos(c.albedo,c.metallic,c.roughness,c.view,wi)*c.light*c.weight;
            float luminance=dot(c.light,float3(0.2126f,0.7152f,0.0722f));
            r.proposal=float4(TTUrpHardDirectionalProposal(luminance,wi,float3(0,1,0)),luminance,0,0);
        }
        else r.matched.xyz=r.original.xyz;
    }
    Output[id.x]=r;
}
