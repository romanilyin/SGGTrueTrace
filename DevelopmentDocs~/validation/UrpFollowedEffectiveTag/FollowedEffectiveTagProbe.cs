using System;
using System.IO;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using TrueTrace;
using Object=UnityEngine.Object;
using Debug=UnityEngine.Debug;

// Disposable owner upload qualification. No image or performance claim.
public static class FollowedEffectiveTagProbe {
 const int W=128,H=128,Samples=2,TagBit=1<<14;
 static string output;
 static void Need(bool b,string why){if(!b)throw new InvalidOperationException(why);}
 static void Note(string s){File.AppendAllText(Path.Combine(output,"receipt.txt"),s+"\n");Debug.Log("TT effective tag "+s);}
 static RenderTexture Target(){var rt=new RenderTexture(W,H,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){enableRandomWrite=true};Need(rt.Create(),"Actual linear HDR target");return rt;}
 static float MaxAbs(Vector3 x)=>Mathf.Max(Mathf.Abs(x.x),Mathf.Abs(x.y),Mathf.Abs(x.z));
 static void Frame(RayTracingMaster master,Camera cam,RenderTexture rt){
  using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(rt,cmd,true);Graphics.ExecuteCommandBuffer(cmd);}
  var old=RenderTexture.active;RenderTexture.active=rt;var x=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
  try{x.ReadPixels(new Rect(W/2,H/2,1,1),0,0);x.Apply();}finally{RenderTexture.active=old;Object.DestroyImmediate(x);}
 }
 static void CheckTags(AssetManager assets,RayTracingObject ro,int authored,int expected,string label){
  Need(ro.LocalMaterials[0].Tag==authored,label+" serialized tag retained");
  Need(ro.MaterialIndex.Length==1,label+" unique material index");int i=ro.MaterialIndex[0]+ro.MatOffset;
  Need(i>=0&&i<assets._Materials.Length,label+" material index");
  Need(assets._Materials[i].MatData.Tag==expected,label+" CPU aggregate");
  Need(assets.IntersectionMats[i].Tag==expected,label+" CPU intersection aggregate");
  var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
  var gpu=typeof(AssetManager).GetField("MaterialBuffer",flags).GetValue(assets) as ComputeBuffer;
  var intersection=typeof(AssetManager).GetField("IntersectionMaterialBuffer",flags).GetValue(assets) as ComputeBuffer;
  Need(gpu!=null&&gpu.IsValid()&&intersection!=null&&intersection.IsValid(),label+" actual GPU buffers");
  var materialData=new CommonVars.MaterialData[assets._Materials.Length];
  gpu.GetData(materialData,0,0,materialData.Length);
  Need(materialData[i].MatData.Tag==expected,label+" GPU material upload");
  var intersectionData=new CommonVars.IntersectionMatData[assets.IntersectionMats.Length];
  intersection.GetData(intersectionData,0,0,intersectionData.Length);
  Need(intersectionData[i].Tag==expected,label+" GPU intersection upload");
  Note(label+" authored="+authored+" effective="+expected);
 }
 static void NeutralScene(){RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;RenderSettings.ambientIntensity=0;RenderSettings.reflectionIntensity=0;RenderSettings.fog=false;}
 static void RunCase(bool nested){
  bool spot=false;string name=nested?"nested":"self";GameObject root=null,storage=null,cg=null,lg=null;Material mat=null;RenderTexture rasterRt=null,ttRt=null;
  try{
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);Need(EditorSceneManager.SaveScene(scene,"Assets/FullParity-"+name+".unity"),"Owned fixture scene");NeutralScene();
   root=new GameObject("Scene");storage=new GameObject("InstancedStorage");storage.AddComponent<InstancedManager>();var assets=root.AddComponent<AssetManager>();
   var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name="Flat opaque panel";g.transform.SetParent(root.transform,false);g.transform.position=new Vector3(0,0,.1f);g.transform.localScale=new Vector3(8,8,.2f);Object.DestroyImmediate(g.GetComponent<Collider>());
   var shader=Shader.Find("Universal Render Pipeline/Lit");Need(shader,"Actual URP/Lit");
   var color=new Color(.32f,.48f,.64f,1);const float metallic=.35f,roughness=.65f;const float changedSmoothness=.62f,changedRoughness=1f-changedSmoothness;
   mat=new Material(shader){name="Parity matte-metal"};mat.SetColor("_BaseColor",color);mat.SetFloat("_Metallic",metallic);mat.SetFloat("_Smoothness",1-roughness);
   mat.SetFloat("_Surface",0);mat.SetFloat("_WorkflowMode",1);mat.SetFloat("_AlphaClip",0);mat.DisableKeyword("_ALPHATEST_ON");mat.DisableKeyword("_SPECULAR_SETUP");mat.SetFloat("_EnvironmentReflections",0);mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");mat.SetFloat("_SpecularHighlights",1);mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
   g.GetComponent<MeshRenderer>().sharedMaterial=mat;GameObject group=g;if(nested){group=new GameObject("Material owner parent");group.transform.SetParent(root.transform,false);g.transform.SetParent(group.transform,true);}var parent=group.AddComponent<ParentObject>();var ro=g.AddComponent<RayTracingObject>();ro.matfill();
   Need(ro.LocalMaterials!=null&&ro.LocalMaterials.Length==1&&ro.FollowMaterial.Length==1,"Actual local material owner");
   var materialColor=mat.GetColor("_BaseColor");Need(MaxAbs(new Vector3(materialColor.r-color.r,materialColor.g-color.g,materialColor.b-color.b))<.000001f,"Measured Material.GetColor returns exact stored authored RGB");var linear=materialColor.linear;var expectedLinear=new Vector3(linear.r,linear.g,linear.b);Need(MaxAbs(expectedLinear-new Vector3(materialColor.r,materialColor.g,materialColor.b))>.1f,"Nontrivial color-space witness");Note(name+" authored Material.GetColor RGB="+materialColor.ToString("F6")+" linear RGB="+expectedLinear.ToString("F6"));Need(QualitySettings.activeColorSpace==ColorSpace.Linear,"Actual active linear");ro.FollowMaterial[0]=true;var m=ro.LocalMaterials[0];m.BaseColor=new Vector3(.91f,.02f,.77f);m.Metallic=metallic;m.Roughness=roughness;
   m.Tag=(m.Tag&~(1<<4))|(1<<14)|(1<<13);m.MatType=0;m.SpecTrans=0;m.DiffTrans=0;m.emission=0;m.Hue=0;m.Brightness=1;m.Saturation=1;m.Contrast=1;
   m.MetallicRemap=new Vector2(0,1);m.RoughnessRemap=new Vector2(0,1);m.Clearcoat=0;m.Anisotropic=0;m.Sheen=0;ro.LocalMaterials[0]=m;
   cg=new GameObject("Parity camera");cg.tag="MainCamera";var cam=cg.AddComponent<Camera>();cam.enabled=false;cam.transform.position=new Vector3(0,0,-4);cam.transform.rotation=Quaternion.identity;cam.fieldOfView=40;cam.nearClipPlane=.1f;cam.farClipPlane=50;cam.allowHDR=true;cam.allowMSAA=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;cam.aperture=4;cam.shutterSpeed=1f/16f;cam.iso=100;
   cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;
   lg=new GameObject(name+" light");lg.SetActive(false);var light=lg.AddComponent<Light>();light.type=spot?LightType.Spot:LightType.Directional;light.color=Color.white;light.intensity=spot?18:2;light.shadows=LightShadows.None;light.range=10;light.spotAngle=60;light.innerSpotAngle=42;
   if(spot){lg.transform.position=new Vector3(.3f,.2f,-2.5f);lg.transform.LookAt(Vector3.zero);}else lg.transform.rotation=Quaternion.Euler(12,-18,0);
   var lo=lg.AddComponent<RayTracingLights>();lo.ShadowSoftness=0;lo.IsMainSun=!spot;lg.SetActive(true);lo.Init();light.useColorTemperature=false;
   Need(lo.HasInitialized&&lo.ThisLightData.Type==(spot?2:1)&&lo.ThisLightData.Softness==0&&(!spot||lo.ThisLightData.UrpSpotAngle.x>0),"Real eligible packed source");
   Note(name+" light type="+lo.ThisLightData.Type+" packed RGB="+lo.ThisLightData.Radiance+" range="+lo.ThisLightData.Range+" cone="+lo.ThisLightData.UrpSpotAngle+" EV="+TTSettings.ComputeEV100(cam.aperture,cam.shutterSpeed,cam.iso));

   if(nested)mat.SetFloat("_Surface",1);
   ttRt=Target();cam.targetTexture=ttRt;
   var master=root.AddComponent<RayTracingMaster>();master.HDRPorURPRenderInScene=true;master.LoadTT();var s=master.LocalTTSettings;
   s.RenderScale=1;s.MatChangeResetsAccum=true;s.bouncecount=1;s.SamplesPerFrame=1;s.Accumulate=true;s.UseNEE=true;s.UseRussianRoulette=false;s.DenoiserMethod=0;s.UseReSTIRGI=false;s.UseTransmittanceInNEE=false;
   s.PPExposure=false;s.Exposure=1;s.ExposureMode=TTSettings.ManualExposureMode.LinearMultiplier;s.PPToneMap=false;s.PPDoF=false;s.PPBloom=false;s.PPTAA=false;s.PPFXAA=false;s.DoBCS=false;s.DoVignette=false;s.DoSharpen=false;s.DoChromaAber=false;
   s.LightEnergyScale=1;s.IndirectBoost=1;s.BackgroundIntensity=Vector2.zero;s.SceneBackgroundColor=Vector3.zero;s.SecondarySceneBackgroundColor=Vector3.zero;s.BackgroundType=0;s.SecondaryBackgroundType=0;s.MaxSampCount=Samples;s.DoTLASUpdates=true;s.DoPartialRendering=false;
   master.TossCamera(cam);master.Start2();RayTracingMaster.SampleCount=0;master._currentSample=0;
   var sw=Stopwatch.StartNew();while(sw.Elapsed.TotalSeconds<60&&RayTracingMaster.SampleCount<Samples){Frame(master,cam,ttRt);System.Threading.Thread.Sleep(5);}
   Need(RayTracingMaster.SampleCount>=Samples&&assets.RenderQue.Count==1&&assets.UnityLightCount==1&&parent.HasBuildResult&&assets.RunningTasks==0,name+" actual native owner ready");
   int initial=ro.LocalMaterials[0].Tag;
   Need((initial&TagBit)!=0,name+" authored tag");
   CheckTags(assets,ro,initial,nested?initial&~TagBit:initial,name+" initial source");
   void Transition(string label,Action mutate, bool eligible, bool manual=false, bool untagged=false, bool invisible=false)
   {
    mutate();ro.FollowMaterial[0]=!manual;ro.InvisibleOverride=invisible;var local=ro.LocalMaterials[0];local.Tag=untagged?initial&~TagBit:initial;ro.LocalMaterials[0]=local;
    int authored=local.Tag;int expected=eligible||manual||untagged?authored:authored&~TagBit;
    // Test actual parent chain branch (self or nested) prior to the normal aggregate queue.
    ro.CallMaterialOverride(true,false);ro.UpdateParentChain();
    Need(ro.LocalMaterialIndex[0]>=0&&ro.LocalMaterialIndex[0]<parent._Materials.Count,label+" actual local parent index");
    Need(parent._Materials[ro.LocalMaterialIndex[0]].MatData.Tag==expected,label+" parent chain");
    Need(ro.LocalMaterials[0].Tag==authored,label+" local unchanged after parent");
    if(invisible)expected|=1<<7;
    sw.Restart();do{Frame(master,cam,ttRt);System.Threading.Thread.Sleep(5);}while(sw.Elapsed.TotalSeconds<60&&assets.MaterialsChanged.Count!=0);
    Need(assets.MaterialsChanged.Count==0,label+" queue consumed");
    CheckTags(assets,ro,authored,expected,name+" "+label);
   }
   if(nested)Transition("initial-return",()=>mat.SetFloat("_Surface",0),true);
   Transition("surface-invalid",()=>mat.SetFloat("_Surface",1),false);
   Transition("surface-return",()=>mat.SetFloat("_Surface",0),true);
   Transition("workflow-invalid",()=>mat.SetFloat("_WorkflowMode",0),false);
   Transition("workflow-return",()=>mat.SetFloat("_WorkflowMode",1),true);
   Transition("alpha-invalid",()=>mat.SetFloat("_AlphaClip",1),false);
   Transition("alpha-return",()=>mat.SetFloat("_AlphaClip",0),true);
   Transition("specular-keyword",()=>mat.EnableKeyword("_SPECULAR_SETUP"),false);
   Transition("specular-return",()=>mat.DisableKeyword("_SPECULAR_SETUP"),true);
   Transition("clip-keyword",()=>mat.EnableKeyword("_ALPHATEST_ON"),false);
   Transition("clip-return",()=>mat.DisableKeyword("_ALPHATEST_ON"),true);
   Transition("manual-invalid-source",()=>mat.SetFloat("_Surface",1),false,true);
   Transition("untagged-invalid-source",()=>{},false,false,true);
   Transition("invisible-invalid-source",()=>{},false,false,false,true);
   Transition("final-return",()=>mat.SetFloat("_Surface",0),true);
  }finally{
   if(cg!=null)cg.GetComponent<Camera>().targetTexture=null;
   if(root!=null)Object.DestroyImmediate(root);if(storage!=null)Object.DestroyImmediate(storage);if(cg!=null)Object.DestroyImmediate(cg);if(lg!=null)Object.DestroyImmediate(lg);
   if(rasterRt!=null){rasterRt.Release();Object.DestroyImmediate(rasterRt);}if(ttRt!=null){ttRt.Release();Object.DestroyImmediate(ttRt);}if(mat!=null)Object.DestroyImmediate(mat);
  }
 }
 public static void Run(){
  var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-parityOutput");if(i<0||i+1>=args.Length)throw new InvalidOperationException("Output");output=args[i+1];Directory.CreateDirectory(output);
  var urp=GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;float oldScale=urp!=null?urp.renderScale:0;
  try{Need(urp!=null&&PlayerSettings.colorSpace==ColorSpace.Linear&&SystemInfo.supportsInlineRayTracing,"Actual URP linear HardwareRT");urp.renderScale=1;RunCase(false);RunCase(true);Note("PASS");EditorApplication.Exit(0);}
  catch(Exception e){Note("FAIL "+e);EditorApplication.Exit(1);}
  finally{if(urp!=null)urp.renderScale=oldScale;}
 }
}