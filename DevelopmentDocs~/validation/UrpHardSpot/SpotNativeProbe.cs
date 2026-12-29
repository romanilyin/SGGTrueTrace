using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using LightData = CommonVars.LightData;
namespace TrueTrace {
public static class SpotNativeProbe {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("FAIL "+what);checks++;}
    static bool Near(float a,float b,float tol=1e-4f)=>Mathf.Abs(a-b)<=tol;
    static Vector2 Reference(float inner,float outer) {
        outer=Mathf.Max(2.6f,outer);
        float ci=Mathf.Cos(Mathf.Deg2Rad*inner*.5f),co=Mathf.Cos(Mathf.Deg2Rad*outer*.5f);
        float x=1/Mathf.Max(.001f,ci-co);
        return new Vector2(x,-co*x);
    }
    static void CheckPair(Vector2 a,Vector2 b,string name){
        Check(Near(a.x,b.x)&&Near(a.y,b.y),name+" actual="+a+" expected="+b);
    }
    public static void Run(){
        GameObject go=null;
        Texture2D texture=null;
        URPLightFalloffSettings falloff=null;
        LightFalloffMode oldMode=default;
        var oldPipeline=GraphicsSettings.defaultRenderPipeline;
        string receipt=Path.GetFullPath("SpotReceipt.txt");
        try {
            var pipeline=UniversalRenderPipelineAsset.Create();
            AssetDatabase.CreateAsset(pipeline,"Assets/ProbePipeline.asset");
            GraphicsSettings.defaultRenderPipeline=pipeline;
            var t=typeof(UniversalRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineGlobalSettings");
            var ensure=t.GetMethod("Ensure",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            ensure.Invoke(null,new object[]{true});
            Check(GraphicsSettings.TryGetRenderPipelineSettings<URPLightFalloffSettings>(out falloff),"actual URP graphics settings");
            oldMode=falloff.lightFalloffMode;
            falloff.lightFalloffMode=LightFalloffMode.InverseSquared;
            go=new GameObject("HardSpotProbe");
            go.SetActive(false);
            var light=go.AddComponent<Light>();light.type=LightType.Spot;light.spotAngle=60;light.innerSpotAngle=40;light.range=10;
            var owner=go.AddComponent<RayTracingLights>();
            go.SetActive(true);
            Check(owner.HasInitialized,"actual owner OnEnable init");
            CheckPair(owner.ThisLightData.UrpSpotAngle,Reference(light.innerSpotAngle,light.spotAngle),"initial cone");
            Vector2 legacy=owner.ThisLightData.SpotAngle;
            Check(owner.ThisLightData.Type==2,"spot type");
            Check(RayTracingMaster._rayTracingLights.Contains(owner),"registration stub observed");
            Check(Marshal.SizeOf<LightData>()==92,"managed stride92");
            Check(Marshal.OffsetOf<LightData>("UrpSpotAngle").ToInt32()==84,"offset84");
            light.innerSpotAngle=20;
            Check(owner.CallHasUpdated(),"inner-only update");
            CheckPair(owner.ThisLightData.UrpSpotAngle,Reference(light.innerSpotAngle,light.spotAngle),"updated cone");
            CheckPair(owner.ThisLightData.SpotAngle,legacy,"legacy coefficients unchanged on inner-only update");
            texture=new Texture2D(2,2);
            light.cookie=texture;
            Check(owner.CallHasUpdated(),"cookie update");
            Check(owner.ThisLightData.UrpSpotAngle==Vector2.zero,"cookie fallback");
            light.cookie=null;owner.IESProfile=texture;
            owner.CallHasUpdated();Check(owner.ThisLightData.UrpSpotAngle==Vector2.zero,"IES fallback");
            owner.IESProfile=null;Check(owner.CallHasUpdated(),"IES removed");
            CheckPair(owner.ThisLightData.UrpSpotAngle,Reference(light.innerSpotAngle,light.spotAngle),"restored cone");
            falloff.lightFalloffMode=LightFalloffMode.Quadratic;
            Check(owner.CallHasUpdated(),"quadratic change");Check(owner.ThisLightData.UrpSpotAngle==Vector2.zero,"quadratic fallback");
            falloff.lightFalloffMode=LightFalloffMode.InverseSquared;Check(owner.CallHasUpdated(),"inverse restored");
            light.innerSpotAngle=40;owner.CallHasUpdated();
            // Recreate re-enable first upload path for a previously initialized serialized owner.
            go.SetActive(false);owner.ThisLightData.UrpSpotAngle=Vector2.zero;go.SetActive(true);
            CheckPair(owner.ThisLightData.UrpSpotAngle,Reference(light.innerSpotAngle,light.spotAngle),"old serialized zero restored before upload");
            owner.ThisLightData.IESTex=new Vector2Int(-1,0);
            owner.ThisLightData.Range=10;owner.ThisLightData.Direction=Vector3.forward;owner.ThisLightData.Position=Vector3.zero;
            owner.ThisLightData.Radiance=new Vector3(1,2,3);
            var data=owner.ThisLightData;
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/SpotProbe.compute");
            Check(shader!=null,"shader import");int k=shader.FindKernel("Main");
            using(var buf=new ComputeBuffer(1,Marshal.SizeOf<LightData>()))
            using(var output=new ComputeBuffer(4,16)){
                buf.SetData(new[]{data});shader.SetBuffer(k,"Lights",buf);shader.SetBuffer(k,"Output",output);shader.Dispatch(k,1,1,1);
                var read=new Vector4[4];output.GetData(read);
                Check(Near(read[0].x,1)&&Near(read[0].y,2)&&Near(read[0].z,3)&&Near(read[0].w,10),"actual HLSL prefix and range");
                Check(Near(read[1].x,data.UrpSpotAngle.x)&&Near(read[1].y,data.UrpSpotAngle.y),"actual HLSL appended cone");
                Check(read[1].z==1&&read[1].w==1,"helper eligibility and valid");
                float theta=25*Mathf.Deg2Rad;float c=Mathf.Cos(theta);
                float cone=Mathf.Clamp01((c-Mathf.Cos(30*Mathf.Deg2Rad))/Mathf.Max(.001f,Mathf.Cos(20*Mathf.Deg2Rad)-Mathf.Cos(30*Mathf.Deg2Rad)));
                float fade=1-.25f*.25f; float expected=cone*cone*fade*fade;
                Check(Near(read[2].x,expected,1e-4f)&&Near(read[2].y,25)&&read[2].z>0,"actual GPU attenuation/proposal");
                Check(read[3]==Vector4.zero,"actual GPU invalid/fallback controls");
                File.WriteAllText(receipt,$"PASS checks={checks} graphics={SystemInfo.graphicsDeviceName} stride={buf.stride} attenuation={read[2].x:R} expected={expected:R}");
            }
            Debug.Log(File.ReadAllText(receipt));
        }catch(Exception e){File.WriteAllText(receipt,"FAIL "+e);Debug.LogException(e);EditorApplication.Exit(1);}
        finally{
            if(falloff!=null)falloff.lightFalloffMode=oldMode;
            GraphicsSettings.defaultRenderPipeline=oldPipeline;
            if(go!=null)UnityEngine.Object.DestroyImmediate(go);
            if(texture!=null)UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
}
