using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using TrueTrace;
using Object=UnityEngine.Object;
using Debug=UnityEngine.Debug;

// Existing merged source only: real URP camera render vs ordinary TrueTrace owner.
// This is direct-light integration qualification, not an FPS or image quality test.
public static class FullRendererDirectParity {
 static int W=128,H=128;const int ROI=16,Samples=32;
 static string output;
 static void Need(bool b,string why){if(!b)throw new InvalidOperationException(why);}
 static void Note(string s){File.AppendAllText(Path.Combine(output,"receipt.txt"),s+"\n");Debug.Log("TT full parity "+s);}
 static RenderTexture Target(){var rt=new RenderTexture(W,H,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){enableRandomWrite=true};Need(rt.Create(),"Actual linear HDR target");return rt;}
 static Color[] Read(RenderTexture rt,string name){
  var old=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(W,H,TextureFormat.RGBAFloat,false,true);
  try{tex.ReadPixels(new Rect(0,0,W,H),0,0);tex.Apply();var p=tex.GetPixels();
   Need(p.All(c=>float.IsFinite(c.r)&&float.IsFinite(c.g)&&float.IsFinite(c.b)),"Actual finite readback "+name);
   using(var f=new BinaryWriter(File.Create(Path.Combine(output,name+".rgba32f")))){foreach(var c in p){f.Write(c.r);f.Write(c.g);f.Write(c.b);f.Write(c.a);}}
   File.WriteAllBytes(Path.Combine(output,name+".exr"),tex.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat));return p;
  }finally{RenderTexture.active=old;Object.DestroyImmediate(tex);}
 }
 static Color[] Raster(Camera cam,RenderTexture target,string name){
  var req=new UniversalRenderPipeline.SingleCameraRequest{destination=target};
  Need(RenderPipeline.SupportsRenderRequest(cam,req),"Actual URP single-camera render request");
  RenderPipeline.SubmitRenderRequest(cam,req);return Read(target,name);
 }
 static Color[] Center(Color[] p){
  var a=new Color[ROI*ROI];int k=0;
  for(int y=(H-ROI)/2;y<(H+ROI)/2;y++)for(int x=(W-ROI)/2;x<(W+ROI)/2;x++)a[k++]=p[y*W+x];
  return a;
 }
 static float Y(Color c)=>c.r*.2126f+c.g*.7152f+c.b*.0722f;
 static Vector3 Mean(Color[] a)=>new Vector3(a.Average(x=>x.r),a.Average(x=>x.g),a.Average(x=>x.b));
 static float MaxAbs(Vector3 x)=>Mathf.Max(Mathf.Abs(x.x),Mathf.Abs(x.y),Mathf.Abs(x.z));
 static void Compare(string name,Color[] raster,Color[] dark,Color[] path,bool? expectPass){
  var a=Center(raster);var b=Center(path);var z=Center(dark);
  var am=Mean(a);var bm=Mean(b);var zm=Mean(z);
  Need(a.All(c=>Y(c)>0.003f),"Actual positive reference ROI "+name);
  Need(MaxAbs(zm)<.0001f,"Dark URP control "+name+" "+zm);
  var errors=a.Select((c,i)=>Mathf.Abs(Y(b[i])-Y(c))/Mathf.Max(Y(c),1e-5f)).OrderBy(x=>x).ToArray();
  var meanRatio=MaxAbs(new Vector3((bm.x-am.x)/Mathf.Max(am.x,1e-5f),(bm.y-am.y)/Mathf.Max(am.y,1e-5f),(bm.z-am.z)/Mathf.Max(am.z,1e-5f)));
  float p95=errors[(int)Mathf.Floor(.95f*(errors.Length-1))];
  Note(name+" actual comparison reference center RGB="+am.ToString("F6")+" TT RGB="+bm.ToString("F6")+" dark="+zm.ToString("F6")+" max mean channel relative="+meanRatio+" p95 luminance relative="+p95);
  bool passed=meanRatio<=.03f&&p95<=.05f;Note(name+" strict selected reference gate="+(passed?"PASS":"FAIL"));Need(!expectPass.HasValue||passed==expectPass.Value,"Expected actual parity outcome "+name+" expected="+expectPass);
 }
 static void CheckActualMaterial(AssetManager assets,RayTracingObject ro,float expected,Vector3 color,string name){
  Need(ro.MaterialIndex!=null&&ro.MaterialIndex.Length==1,"Actual unique material index");int i=ro.MaterialIndex[0]+ro.MatOffset;
  Need(i>=0&&i<assets._Materials.Length,"Actual aggregate material index");var cpu=assets._Materials[i].MatData;
  Need(Mathf.Abs(cpu.Roughness-expected)<.000001f&&MaxAbs(cpu.BaseColor-color)<.000001f&&(cpu.Tag&(1<<14))!=0,"Actual aggregate scalar/color/tag");
  var field=typeof(AssetManager).GetField("MaterialBuffer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);Need(field!=null,"Actual source buffer field");var gpu=field.GetValue(assets) as ComputeBuffer;Need(gpu!=null&&gpu.IsValid()&&gpu.count>=assets._Materials.Length,"Actual GPU material buffer");var data=new CommonVars.MaterialData[assets._Materials.Length];gpu.GetData(data,0,0,data.Length);var value=data[i].MatData;
  Need(Mathf.Abs(value.Roughness-expected)<.000001f&&MaxAbs(value.BaseColor-color)<.000001f&&(value.Tag&(1<<14))!=0,"Actual uploaded GPU scalar/color/tag");
  Note(name+" actual material index="+i+" aggregate roughness="+cpu.Roughness+" uploaded roughness="+value.Roughness);
 }
 static void RenderLattice(RayTracingMaster master,TTSettings settings,Camera cam,RenderTexture rt,bool active,string name){
  Need(RayTracingMaster.SampleCount>=Samples&&master.CenteredPrimarySamplesActive!=active,"Prior accumulation and distinct requested mode");
  int oldSamples=RayTracingMaster.SampleCount,oldSeed=master._currentSample,frames=0;bool sawReset=false;settings.CenterStandardPrimarySamples=active;var sw=Stopwatch.StartNew();
  do{
   using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(rt,cmd,true);Graphics.ExecuteCommandBuffer(cmd);}
   var old=RenderTexture.active;RenderTexture.active=rt;var x=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);x.ReadPixels(new Rect(W/2,H/2,1,1),0,0);x.Apply();RenderTexture.active=old;Object.DestroyImmediate(x);
   frames++;if(RayTracingMaster.SampleCount<oldSamples)sawReset=true;Need(master._currentSample>=oldSeed,"Original seed stream not reset");System.Threading.Thread.Sleep(5);
  }while(sw.Elapsed.TotalSeconds<60&&(!sawReset||master.CenteredPrimarySamplesActive!=active||RayTracingMaster.SampleCount<Samples));
  Need(sawReset&&master.CenteredPrimarySamplesActive==active&&RayTracingMaster.SampleCount>=Samples&&master._currentSample>oldSeed,"Actual effective mode toggle, new accumulation, preserved seed");
  Note(name+" actual mode="+active+" natural accumulation reset frames="+frames+" samples="+RayTracingMaster.SampleCount+" seed="+oldSeed+"->"+master._currentSample);
 } static void NeutralScene(){RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;RenderSettings.ambientIntensity=0;RenderSettings.reflectionIntensity=0;RenderSettings.fog=false;}
 static void RunCase(bool spot,bool heldout){
  W=heldout?160:128;H=heldout?96:128;string name=(spot?"spot":"directional")+(heldout?"-holdout":"");GameObject root=null,storage=null,cg=null,lg=null;Material mat=null;RenderTexture rasterRt=null,ttRt=null;
  try{
   var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);Need(EditorSceneManager.SaveScene(scene,"Assets/FullParity-"+name+".unity"),"Owned fixture scene");NeutralScene();
   root=new GameObject("Scene");storage=new GameObject("InstancedStorage");storage.AddComponent<InstancedManager>();var assets=root.AddComponent<AssetManager>();
   var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name="Flat opaque panel";g.transform.SetParent(root.transform,false);g.transform.position=new Vector3(0,0,.1f);g.transform.localScale=new Vector3(8,8,.2f);Object.DestroyImmediate(g.GetComponent<Collider>());
   var shader=Shader.Find("Universal Render Pipeline/Lit");Need(shader,"Actual URP/Lit");
   var color=heldout?new Color(.71f,.29f,.12f,1):new Color(.32f,.48f,.64f,1);const float metallic=.35f;float roughness=heldout?.43f:.38f;
   mat=new Material(shader){name="Parity matte-metal"};mat.SetColor("_BaseColor",color);mat.SetFloat("_Metallic",metallic);mat.SetFloat("_Smoothness",1-roughness);
   mat.SetFloat("_Surface",0);mat.SetFloat("_WorkflowMode",1);mat.SetFloat("_AlphaClip",0);mat.DisableKeyword("_ALPHATEST_ON");mat.DisableKeyword("_SPECULAR_SETUP");mat.SetFloat("_EnvironmentReflections",0);mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");mat.SetFloat("_SpecularHighlights",1);mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
   g.GetComponent<MeshRenderer>().sharedMaterial=mat;var parent=g.AddComponent<ParentObject>();var ro=g.AddComponent<RayTracingObject>();ro.matfill();
   Need(ro.LocalMaterials!=null&&ro.LocalMaterials.Length==1&&ro.FollowMaterial.Length==1,"Actual local material owner");
   var materialColor=mat.GetColor("_BaseColor");Need(MaxAbs(new Vector3(materialColor.r-color.r,materialColor.g-color.g,materialColor.b-color.b))<.000001f,"Measured Material.GetColor returns exact stored authored RGB");var linear=materialColor.linear;var expectedLinear=new Vector3(linear.r,linear.g,linear.b);Need(MaxAbs(expectedLinear-new Vector3(materialColor.r,materialColor.g,materialColor.b))>.1f,"Nontrivial color-space witness");Note(name+" authored Material.GetColor RGB="+materialColor.ToString("F6")+" linear RGB="+expectedLinear.ToString("F6"));Need(QualitySettings.activeColorSpace==ColorSpace.Linear,"Actual active linear");ro.FollowMaterial[0]=true;var m=ro.LocalMaterials[0];m.BaseColor=new Vector3(.91f,.02f,.77f);m.Metallic=metallic;m.Roughness=roughness;
   m.Tag=(m.Tag&~(1<<4))|(1<<14);m.MatType=0;m.SpecTrans=0;m.DiffTrans=0;m.emission=0;m.Hue=0;m.Brightness=1;m.Saturation=1;m.Contrast=1;
   m.MetallicRemap=new Vector2(0,1);m.RoughnessRemap=new Vector2(0,1);m.Clearcoat=0;m.Anisotropic=0;m.Sheen=0;ro.LocalMaterials[0]=m;
   cg=new GameObject("Parity camera");cg.tag="MainCamera";var cam=cg.AddComponent<Camera>();cam.enabled=false;cam.transform.position=heldout?new Vector3(.22f,-.13f,-4.7f):new Vector3(0,0,-4);cam.transform.rotation=heldout?Quaternion.LookRotation(new Vector3(-.2f,.15f,4.7f),Vector3.up):Quaternion.identity;cam.fieldOfView=heldout?47:40;cam.aspect=(float)W/H;cam.nearClipPlane=.1f;cam.farClipPlane=50;cam.allowHDR=true;cam.allowMSAA=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;cam.aperture=4;cam.shutterSpeed=1f/16f;cam.iso=100;
   cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;
   lg=new GameObject(name+" light");lg.SetActive(false);var light=lg.AddComponent<Light>();light.type=spot?LightType.Spot:LightType.Directional;light.color=Color.white;light.intensity=spot?(heldout?20:18):(heldout?1.7f:2);light.shadows=LightShadows.None;light.range=10;light.spotAngle=heldout?55:60;light.innerSpotAngle=heldout?35:42;
   if(spot){lg.transform.position=heldout?new Vector3(-.48f,.31f,-2.8f):new Vector3(.3f,.2f,-2.5f);lg.transform.LookAt(heldout?new Vector3(.1f,-.05f,0):Vector3.zero);}else lg.transform.rotation=heldout?Quaternion.Euler(-14,21,0):Quaternion.Euler(12,-18,0);
   var lo=lg.AddComponent<RayTracingLights>();lo.ShadowSoftness=0;lo.IsMainSun=!spot;lg.SetActive(true);lo.Init();light.useColorTemperature=false;
   Need(lo.HasInitialized&&lo.ThisLightData.Type==(spot?2:1)&&lo.ThisLightData.Softness==0&&(!spot||lo.ThisLightData.UrpSpotAngle.x>0),"Real eligible packed source");
   Note(name+" light type="+lo.ThisLightData.Type+" packed RGB="+lo.ThisLightData.Radiance+" range="+lo.ThisLightData.Range+" cone="+lo.ThisLightData.UrpSpotAngle+" EV="+TTSettings.ComputeEV100(cam.aperture,cam.shutterSpeed,cam.iso));
   rasterRt=Target();ttRt=Target();cam.targetTexture=rasterRt;cam.aspect=(float)W/H;
   light.enabled=false;var dark=Raster(cam,rasterRt,name+"-urp-dark");light.enabled=true;
   var raster=Raster(cam,rasterRt,name+"-urp");
   var master=root.AddComponent<RayTracingMaster>();master.HDRPorURPRenderInScene=true;master.LoadTT();var s=master.LocalTTSettings;
   s.RenderScale=1;s.CenterStandardPrimarySamples=false;s.MatChangeResetsAccum=true;s.bouncecount=1;s.SamplesPerFrame=1;s.Accumulate=true;s.UseNEE=true;s.UseRussianRoulette=false;s.DenoiserMethod=0;s.UseReSTIRGI=false;s.UseTransmittanceInNEE=false;
   s.UpscalerMethod=0;s.PPExposure=false;s.Exposure=1;s.ExposureMode=TTSettings.ManualExposureMode.LinearMultiplier;s.PPToneMap=false;s.PPDoF=false;s.PPBloom=false;s.PPTAA=false;s.PPFXAA=false;s.DoBCS=false;s.DoVignette=false;s.DoSharpen=false;s.DoChromaAber=false;
   s.LightEnergyScale=1;s.IndirectBoost=1;s.BackgroundIntensity=Vector2.zero;s.SceneBackgroundColor=Vector3.zero;s.SecondarySceneBackgroundColor=Vector3.zero;s.BackgroundType=0;s.SecondaryBackgroundType=0;s.MaxSampCount=Samples;s.DoTLASUpdates=true;s.DoPartialRendering=false;
   cam.targetTexture=ttRt;master.TossCamera(cam);master.Start2();RayTracingMaster.SampleCount=0;master._currentSample=0;var sw=Stopwatch.StartNew();
   int frames=0;while(sw.Elapsed.TotalSeconds<60&&RayTracingMaster.SampleCount<Samples){
    using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(ttRt,cmd,true);Graphics.ExecuteCommandBuffer(cmd);}
    var old=RenderTexture.active;RenderTexture.active=ttRt;var x=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);x.ReadPixels(new Rect(W/2,H/2,1,1),0,0);x.Apply();RenderTexture.active=old;Object.DestroyImmediate(x);
    frames++;System.Threading.Thread.Sleep(5);
   }
   Need(RayTracingMaster.SampleCount>=Samples&&assets.RenderQue.Count==1&&assets.UnityLightCount==1&&parent.HasBuildResult&&assets.RunningTasks==0,"Actual full renderer admission and sample count "+name);
   Need(assets._Materials!=null&&assets._Materials.Any(x=>(x.MatData.Tag&(1<<14))!=0&&Mathf.Abs(x.MatData.Metallic-metallic)<.0001f&&Mathf.Abs(x.MatData.Roughness-roughness)<.0001f&&MaxAbs(x.MatData.BaseColor-expectedLinear)<.000001f),"Actual aggregated tagged material");
   Need(assets.UnityLights!=null&&assets.UnityLights.Count==1&&assets.UnityLights[0].Type==(spot?2:1)&&assets.UnityLights[0].Softness==0&&(!spot||assets.UnityLights[0].UrpSpotAngle.x>0),"Actual owned light upload data");
   Note(name+" native path frames="+frames+" samples="+RayTracingMaster.SampleCount+" actual owners="+assets.RenderQue.Count+" lights="+assets.UnityLightCount+" material tag14 confirmed");
   Need(!master.CenteredPrimarySamplesActive&&!s.CenterStandardPrimarySamples,"Default existing lattice OFF");CheckActualMaterial(assets,ro,roughness,expectedLinear,name+" initial");var off=Read(ttRt,name+"-off-tt");Compare(name+" OFF vs URP",raster,dark,off,!heldout&&spot?(bool?)false:null);
   RenderLattice(master,s,cam,ttRt,true,name+" ON");CheckActualMaterial(assets,ro,roughness,expectedLinear,name+" ON");var on=Read(ttRt,name+"-on-tt");Compare(name+" ON vs URP",raster,dark,on,true);
   RenderLattice(master,s,cam,ttRt,false,name+" OFF restored");var restored=Read(ttRt,name+"-off-restored-tt");Compare(name+" OFF restored vs original",off,dark,restored,true);
   // Actual effective refusal of a non-full viewport (no parity claim for it).
   s.CenterStandardPrimarySamples=true;var rect=cam.rect;cam.rect=new Rect(0,0,.8f,1);Need(!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Viewport unsupported");
   using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(ttRt,cmd,true);Graphics.ExecuteCommandBuffer(cmd);}
   Need(!master.CenteredPrimarySamplesActive,"Actual unsupported renderer stays legacy");cam.rect=rect;cam.aspect=(float)W/H;
   Need(s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Actual supported camera");
   int expectedAspect=BitConverter.SingleToInt32Bits((float)W/H);Need(BitConverter.SingleToInt32Bits(cam.aspect)==expectedAspect,"Exact stored binary32 aspect match");
   cam.aspect=BitConverter.Int32BitsToSingle(expectedAspect+1);
   Need(BitConverter.SingleToInt32Bits(cam.aspect)!=expectedAspect&&!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Different binary32 aspect refused (even one ULP)");
   cam.aspect=(float)W/H;Need(s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Exact stored aspect restored");Note(name+" actual exact binary32 aspect match, neighboring value refused");
   Need(!s.CanCenterStandardPrimarySamples(cam,W-1,H,W,H,false,false,false,Vector2.one)&&!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,true,false,false,Vector2.one)&&!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,true,false,Vector2.one)&&!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,true,Vector2.one)&&!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,new Vector2(.9f,1)),"Unsupported size/chained/panorama/SDF/projection refused");
   s.UseReSTIRGI=true;Need(!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"ReSTIR refused");s.UseReSTIRGI=false;s.DenoiserMethod=1;Need(!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Denoiser refused");s.DenoiserMethod=0;
   s.PPDoF=true;Need(!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"DoF refused");s.PPDoF=false;s.DoPartialRendering=true;Need(!s.CanCenterStandardPrimarySamples(cam,W,H,W,H,false,false,false,Vector2.one),"Partial refused");s.DoPartialRendering=false;
   s.CenterStandardPrimarySamples=false;Note(name+" unsupported actual viewport remained OFF and other mode admission controls PASS");
  }finally{
   if(cg!=null)cg.GetComponent<Camera>().targetTexture=null;
   if(root!=null)Object.DestroyImmediate(root);if(storage!=null)Object.DestroyImmediate(storage);if(cg!=null)Object.DestroyImmediate(cg);if(lg!=null)Object.DestroyImmediate(lg);
   if(rasterRt!=null){rasterRt.Release();Object.DestroyImmediate(rasterRt);}if(ttRt!=null){ttRt.Release();Object.DestroyImmediate(ttRt);}if(mat!=null)Object.DestroyImmediate(mat);
  }
 }
 public static void Run(){
  var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-parityOutput");Need(i>=0&&i+1<args.Length,"Output");output=args[i+1];Directory.CreateDirectory(output);
  var urp=GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;float oldScale=urp!=null?urp.renderScale:0;
  try{
   Note(Application.unityVersion+" "+SystemInfo.graphicsDeviceType+" "+SystemInfo.graphicsDeviceName);
   Need(urp!=null&&PlayerSettings.colorSpace==ColorSpace.Linear&&SystemInfo.supportsInlineRayTracing,"Actual URP/linear/HardwareRT");
   Need(urp.mainLightRenderingMode==LightRenderingMode.PerPixel&&urp.additionalLightsRenderingMode==LightRenderingMode.PerPixel,"Actual URP per-pixel direct source");
   urp.renderScale=1;Need(urp.supportsHDR&&urp.msaaSampleCount==1,"Actual HDR unmultisampled reference");
   // Run both independent actual cases even if one disagrees; no tolerance adaptation.
   var errors=new System.Collections.Generic.List<Exception>();
   foreach(bool heldout in new[]{false,true})foreach(bool spot in new[]{false,true})try{RunCase(spot,heldout);}catch(Exception e){Note("CASE FAIL "+(spot?"spot":"directional")+(heldout?"-holdout":"")+" "+e);errors.Add(e);}
   Need(errors.Count==0,"Full direct parity failure in "+errors.Count+" cases");Note("PASS");EditorApplication.Exit(0);
  }catch(Exception e){Note("FAIL "+e);EditorApplication.Exit(1);}
  finally{if(urp!=null)urp.renderScale=oldScale;}
 }
}