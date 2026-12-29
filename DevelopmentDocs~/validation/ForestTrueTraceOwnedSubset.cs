using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;


using TrueTrace;
using Object=UnityEngine.Object;
using Debug=UnityEngine.Debug;

public static class ForestTrueTraceOwnedSubset
{
 const string D="Assets/_NvidiaForestReference/LightingProbe";
 const int W=2048,H=1152,N=1024;
 static string output;
 static Camera cam;static Terrain terrain;static RenderTexture rt;
 static Texture2D sync;static GameObject treeRoot,skyObject;
 static TerrainData copyData;
 static RenderPipelineAsset oldQ,oldD;static bool oldFog;
 static readonly List<MeshRenderer> matchedRenderers=new();
 static void Note(string s){File.AppendAllText(Path.Combine(output,"receipt.txt"),s+"\n");Debug.Log("Forest matched subset: "+s);}
 static T Named<T>(string n) where T:Component=>Resources.FindObjectsOfTypeAll<T>().Single(x=>x.gameObject.scene==SceneManager.GetActiveScene()&&x.name==n);
 static GameObject NamedObject(string n)=>Resources.FindObjectsOfTypeAll<GameObject>().Single(x=>x.scene==SceneManager.GetActiveScene()&&x.name==n);
 static uint Hash(uint x){x^=x>>16;x*=0x7feb352d;x^=x>>15;x*=0x846ca68b;x^=x>>16;return x;}
 static void CreateMatchedTrees()
 {
  var td=terrain.terrainData;var all=td.treeInstances;var proto=td.treePrototypes;
  var candidates=new List<(int id,float dist)>();Vector3 eye=cam.transform.position,forward=cam.transform.forward;
  for(int i=0;i<all.Length;i++){
   Vector3 p=terrain.transform.position+Vector3.Scale(all[i].position,td.size),delta=p-eye;
   if(delta.sqrMagnitude>1800f*1800f||Vector3.Dot(delta,forward)<0f)continue;
   var vp=cam.WorldToViewportPoint(p+Vector3.up*6f*all[i].heightScale);
   if(vp.z>0f&&vp.x>-.06f&&vp.x<1.06f&&vp.y>-.06f&&vp.y<1.06f)candidates.Add((i,delta.sqrMagnitude));
  }
  if(candidates.Count<N)throw new Exception("Insufficient bounded real source placement "+candidates.Count);
  var nearest=candidates.OrderBy(x=>x.dist).ThenBy(x=>x.id).Take(N/2).Select(x=>x.id).ToArray();
  var nearSet=new HashSet<int>(nearest);
  var sample=nearest.Concat(candidates.Where(x=>!nearSet.Contains(x.id)).OrderBy(x=>Hash((uint)x.id)).ThenBy(x=>x.id).Take(N/2).Select(x=>x.id)).OrderBy(i=>i).ToArray();
  treeRoot=new GameObject("Matched exact source tree subset "+N);
  var rows=new List<string>{"sourceIndex,prototype,x,y,z,yawRadians,widthScale,heightScale"};
  long expanded=0;var meshSet=new HashSet<Mesh>();
  foreach(int i in sample)
  {
   var t=all[i];var pp=proto[t.prototypeIndex].prefab;
   var world=terrain.transform.position+Vector3.Scale(t.position,td.size);
   var parent=new GameObject("Measured "+i);parent.transform.SetParent(treeRoot.transform,false);
   parent.transform.SetPositionAndRotation(world,Quaternion.Euler(0,t.rotation*Mathf.Rad2Deg,0));parent.transform.localScale=new Vector3(t.widthScale,t.heightScale,t.widthScale);
   foreach(var pr in pp.GetComponent<LODGroup>().GetLODs()[0].renderers)
   {
    var mf=pr.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)continue;
    var o=new GameObject(pr.name);o.transform.SetParent(parent.transform,false);
    var matrix=pp.transform.worldToLocalMatrix*pr.transform.localToWorldMatrix;
    o.transform.localPosition=matrix.GetColumn(3);o.transform.localRotation=matrix.rotation;o.transform.localScale=matrix.lossyScale;
    o.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;var mr=o.AddComponent<MeshRenderer>();mr.sharedMaterials=pr.sharedMaterials;matchedRenderers.Add(mr);meshSet.Add(mf.sharedMesh);
    for(int sub=0;sub<mf.sharedMesh.subMeshCount;sub++)expanded+=(long)mf.sharedMesh.GetIndexCount(sub)/3;
   }
   rows.Add(string.Join(",",new[]{i.ToString(),t.prototypeIndex.ToString(),world.x.ToString("R",CultureInfo.InvariantCulture),world.y.ToString("R",CultureInfo.InvariantCulture),world.z.ToString("R",CultureInfo.InvariantCulture),t.rotation.ToString("R",CultureInfo.InvariantCulture),t.widthScale.ToString("R",CultureInfo.InvariantCulture),t.heightScale.ToString("R",CultureInfo.InvariantCulture)}));
  }
  File.WriteAllLines(Path.Combine(output,"matched-placements.csv"),rows); var sha=BitConverter.ToString(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(Path.Combine(output,"matched-placements.csv")))).Replace("-",""); Note("CSV SHA "+sha);if(sha!="7DD9BAA583B43027BFA456AAC49EC4EBA1177DE6778B73FD603B84F941A05EA7")throw new Exception("Different exact layout");
  copyData=Object.Instantiate(td);copyData.treeInstances=Array.Empty<TreeInstance>();terrain.terrainData=copyData;terrain.drawTreesAndFoliage=false;
  Note("Exact source indices "+sample.Length+" from "+all.Length+"; candidate camera subset "+candidates.Count+"; mesh parts "+matchedRenderers.Count+" unique meshes "+meshSet.Count+" expanded LOD0 triangles "+expanded+"; both renderers share actual transforms and LOD0");
 }
 static void TrueTraceRender()
 {
  var sceneRoot=new GameObject("Scene");
  var storage=new GameObject("InstancedStorage");storage.AddComponent<InstancedManager>();
  var am=sceneRoot.AddComponent<AssetManager>();
  terrain.transform.SetParent(sceneRoot.transform,true);terrain.gameObject.AddComponent<TerrainObject>();
  treeRoot.transform.SetParent(sceneRoot.transform,true);
  NamedObject("SOURCE deterministic rock scatter").transform.SetParent(sceneRoot.transform,true);
  // Every source mesh renderer is represented either as a real standalone or exact shared mesh/material instance.
  var meshes=Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r=>r.gameObject.scene==SceneManager.GetActiveScene()&&r.GetComponent<MeshFilter>()?.sharedMesh).ToArray();
  var prototypes=new Dictionary<string,ParentObject>();int standalone=0,instances=0;
  foreach(var mr in meshes)
  {
   var mf=mr.GetComponent<MeshFilter>();var obj=mr.gameObject;var mesh=mf.sharedMesh;if(!obj.transform.IsChildOf(sceneRoot.transform))obj.transform.SetParent(sceneRoot.transform,true);
   // At least one real authored mesh must be present in RenderQue, not just instance queue.
   if(standalone==0&&!obj.transform.IsChildOf(treeRoot.transform))
   {
    obj.AddComponent<ParentObject>();obj.AddComponent<RayTracingObject>();standalone++;continue;
   }
   string k=EntityId.ToULong(mesh.GetEntityId())+":"+string.Join(",",mr.sharedMaterials.Select(m=>m?EntityId.ToULong(m.GetEntityId()).ToString():"none"));
   if(!prototypes.TryGetValue(k,out var po)){
    var p=new GameObject("Shared exact "+mesh.name);p.transform.SetParent(storage.transform,false);
    p.AddComponent<MeshFilter>().sharedMesh=mesh;p.AddComponent<MeshRenderer>().sharedMaterials=mr.sharedMaterials;
    po=p.AddComponent<ParentObject>();p.AddComponent<RayTracingObject>();prototypes[k]=po;
   }
   Object.DestroyImmediate(mr);Object.DestroyImmediate(mf);
   var io=obj.AddComponent<InstancedObject>();io.InstanceParent=po;instances++;
  }
  var light=Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(x=>x.type==LightType.Directional);
  var rl=light.gameObject.AddComponent<RayTracingLights>();rl.IsMainSun=true;rl.Init();
  var master=sceneRoot.AddComponent<RayTracingMaster>();master.HDRPorURPRenderInScene=true;
  var settings=master.LocalTTSettings;if(!settings){master.LoadTT();settings=master.LocalTTSettings;}
  if(!settings)throw new Exception("Missing actual TrueTrace settings");
  settings.RenderScale=1;settings.bouncecount=3;settings.SamplesPerFrame=1;settings.Accumulate=true;settings.UseReSTIRGI=false;settings.DenoiserMethod=0;settings.MainDesiredRes=4096;settings.Exposure=1;settings.PPExposure=false;settings.PPToneMap=true;settings.BackgroundIntensity=new Vector2(.48f,.48f);settings.DoTLASUpdates=true;settings.MaxSampCount=128;
  Note("TrueTrace exact shared meshes "+prototypes.Count+" instances "+instances+" independent "+standalone+"; native terrain heightfield clone (trees empty, identical chosen explicit placements); 3 bounces, full-res, 1 spp/frame, no denoise");
    master.TossCamera(cam);master.Start2();
  // The actual fork schedules workers against a mutable BuildQue index. Do not enter
  // UpdateTLAS, which promotes/removes queue entries, until this one fixed admission has finished.
  var instancer=storage.GetComponent<InstancedManager>();
  var tasks=instancer.CurrentlyActiveTasks.Concat(Enumerable.Range(0,am.BuildQue.Count).Select(i=>am.BuildQue[i].AsyncTask)).Where(t=>t!=null).ToArray();
  Note("Waiting for exact immutable initial build cohort "+tasks.Length+" before first UpdateTLAS.");
  if(!System.Threading.Tasks.Task.WaitAll(tasks,120000))throw new Exception("Initial BVH build timeout; no rendering attempted.");
  var unfinished=Enumerable.Range(0,am.BuildQue.Count).Select(i=>am.BuildQue[i]).Concat(Enumerable.Range(0,instancer.BuildQue.Count).Select(i=>instancer.BuildQue[i])).Where(p=>!p.HasCompleted||p.AggNodes==null||p.AggTriangles==null).ToArray();
  if(unfinished.Length>0)throw new Exception("Incomplete BVH owners after initial tasks: "+string.Join(",",unfinished.Select(p=>p.Name)));
  Note("All initial native BVH tasks completed before first UpdateTLAS: "+tasks.Length); if(prototypes.Values.Any(p=>!p.HasBuildResult))throw new Exception("Missing expected prototype results: "+string.Join(",",prototypes.Values.Where(p=>!p.HasBuildResult).Select(p=>p.name)));
  var watch=Stopwatch.StartNew();var times=new List<double>();
  int previous=-1,frames=0;
  while(watch.Elapsed.TotalSeconds<150&&RayTracingMaster.SampleCount<12)
  {
   var sw=Stopwatch.StartNew();using(var cmd=new CommandBuffer()){cmd.name="Exact local TrueTrace path tracing";master.TossCamera(cam);master.RenderImage(rt,cmd);Graphics.ExecuteCommandBuffer(cmd);}Sync();sw.Stop();
   var current=RayTracingMaster.SampleCount;if(current>previous&&current>=5&&previous>=0)times.Add(sw.Elapsed.TotalMilliseconds);previous=current;
   if(++frames%10==0)Note("TT frame "+frames+" samples "+current+" actual render queue "+am.RenderQue.Count+" instance queue "+am.InstanceRenderQue.Count+" running tasks "+am.RunningTasks);
   if(current==0)Thread.Sleep(20);
  }
  if(RayTracingMaster.SampleCount<8||times.Count<3)throw new Exception("TrueTrace actual sample counter not advanced enough: "+RayTracingMaster.SampleCount);
  if(am.RenderQue.Count!=standalone||instancer.RenderQue.Count!=prototypes.Count||am.InstanceRenderQue.Count!=instances)throw new Exception("Incorrect render admission "+am.RenderQue.Count+"/"+instancer.RenderQue.Count+"/"+am.InstanceRenderQue.Count); Note("Exact render admission independent "+am.RenderQue.Count+" prototype "+instancer.RenderQue.Count+" instances "+am.InstanceRenderQue.Count+" counters "+am.RunningTasks+"/"+instancer.RunningTasks); Shot("TrueTrace-matched-subset.png");ShotDisplay("TrueTrace-baseline-display.png");times.Sort();Note("TT actual sample count "+RayTracingMaster.SampleCount+" timed completed sample frames "+times.Count+" forced-sync median "+times[times.Count/2].ToString("F3")+"ms"); ExposureComparison(master,settings);
 }
 static float[] ReadLinearStats(){
   var small=new RenderTexture(128,72,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
   small.Create();Graphics.Blit(rt,small);
   var p=new Texture2D(128,72,TextureFormat.RGBAFloat,false,true);
   var old=RenderTexture.active;RenderTexture.active=small;p.ReadPixels(new Rect(0,0,128,72),0,0);p.Apply();RenderTexture.active=old;
   var v=p.GetPixels().Select(c=>Vector3.Dot(new Vector3(c.r,c.g,c.b),new Vector3(.2126f,.7152f,.0722f))).OrderBy(x=>x).ToArray();
   Object.DestroyImmediate(p);small.Release();Object.DestroyImmediate(small);return v;
 }
 static void RenderFixed(RayTracingMaster master,bool externalTone=false){
  using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(rt,cmd,externalTone);Graphics.ExecuteCommandBuffer(cmd);}Sync();
 }
 static void ExposureComparison(RayTracingMaster master,TTSettings settings){
  settings.MaxSampCount=RayTracingMaster.SampleCount;
  settings.PPExposure=false;settings.PPToneMap=true;RenderFixed(master,true);
  var raw=ReadLinearStats();float mid=raw[raw.Length/2];Note("raw linear p10/p50/p90 "+raw[raw.Length/10]+"/"+mid+"/"+raw[raw.Length*9/10]);
  if(!(mid>0))throw new Exception("No usable raw linear light");
  settings.PPExposure=true;settings.ExposureAuto=true;RenderFixed(master,true);
  var autoLinear=ReadLinearStats();var pp=(TTPostProcessing)typeof(RayTracingMaster).GetField("TTPostProc",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(master);
  var value=new float[1];pp.ExposureBuffer.GetData(value);float meter=value[0];Note("actual auto meter multiplier "+meter+" linear median "+autoLinear[autoLinear.Length/2]);
  if(!(meter>0&&!float.IsNaN(meter)&&!float.IsInfinity(meter)))throw new Exception("Invalid auto exposure");
  RenderFixed(master);Shot("TrueTrace-auto-exposure.png");ShotDisplay("TrueTrace-auto-display.png");
  settings.ExposureAuto=false;settings.ExposureMode=TTSettings.ManualExposureMode.EV100;settings.SceneLuminanceToNits=1;
  settings.ManualEV100=-Mathf.Log(1.2f*meter,2);
  float[] medians=new float[3];
  for(int i=0;i<3;i++){settings.ExposureCompensationStops=i-1;RenderFixed(master,true);var q=ReadLinearStats();medians[i]=q[q.Length/2];}
  Note("fixed accumulation manual EV100="+settings.ManualEV100+" relative scene-unit calibration, compensation -1/0/+1 linear medians="+string.Join(",",medians)+" sampleCount="+RayTracingMaster.SampleCount);
  if(Mathf.Abs(medians[1]/medians[0]-2)>.015f||Mathf.Abs(medians[2]/medians[1]-2)>.015f)throw new Exception("Scene-linear EV stops mismatch");
  settings.ExposureCompensationStops=0;RenderFixed(master);Shot("TrueTrace-manual-EV-metered.png");
  settings.ExposureAuto=true;RenderFixed(master,true);pp.ExposureBuffer.GetData(value);Note("manual->auto reset multiplier="+value[0]+" initial="+meter);
  if(Mathf.Abs(value[0]/meter-1)>.02f)throw new Exception("Auto reset retained manual state");
  Note("EXPOSURE PASS fixed sample accumulation; external tone mapping path HDR; internal tone mapper one pass.");
 }
 static void ShotDisplay(string name){
  var display=new RenderTexture(W,H,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);display.Create();
  var old=GL.sRGBWrite;GL.sRGBWrite=true;Graphics.Blit(rt,display);GL.sRGBWrite=old;
  var prev=RenderTexture.active;RenderTexture.active=display;var tex=new Texture2D(W,H,TextureFormat.RGB24,false,false);tex.ReadPixels(new Rect(0,0,W,H),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(output,name),tex.EncodeToPNG());RenderTexture.active=prev;Object.DestroyImmediate(tex);display.Release();Object.DestroyImmediate(display);
 }
 static void Sync(){var prev=RenderTexture.active;RenderTexture.active=rt;sync.ReadPixels(new Rect(0,0,1,1),0,0);sync.Apply();RenderTexture.active=prev;}
 static void Shot(string name){var prev=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(W,H,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,W,H),0,0);tex.Apply();File.WriteAllBytes(Path.Combine(output,name),tex.EncodeToPNG());RenderTexture.active=prev;Object.DestroyImmediate(tex);}
 public static void Run()
 { Unity.Collections.NativeLeakDetection.Mode=Unity.Collections.NativeLeakDetectionMode.EnabledWithStackTrace;
  var args=Environment.GetCommandLineArgs();int i=Array.IndexOf(args,"-forestSubsetOut");if(i<0||i+1>=args.Length)throw new Exception("output");output=args[i+1];Directory.CreateDirectory(output);
  Note(Application.unityVersion+" "+SystemInfo.graphicsDeviceType+" "+SystemInfo.graphicsDeviceName);
  oldD=GraphicsSettings.defaultRenderPipeline;oldQ=QualitySettings.renderPipeline;oldFog=RenderSettings.fog;
  EditorSceneManager.OpenScene("Assets/_NvidiaForestReference/NVIDIA-Forest-Assembly-Measured.unity",OpenSceneMode.Single);
  terrain=Named<Terrain>("NVIDIA source EXR, 5km");Named<Terrain>("SGG v4 independent 840m metre-domain, shared context").gameObject.SetActive(false);NamedObject("SGG deterministic rock scatter").SetActive(false);terrain.gameObject.SetActive(true);NamedObject("SOURCE deterministic rock scatter").SetActive(true);
  cam=Named<Camera>("Recovered comparison camera");cam.enabled=false;RenderSettings.fog=false;
  cam.GetUniversalAdditionalCameraData().renderPostProcessing=false;cam.GetUniversalAdditionalCameraData().requiresDepthTexture=true;cam.GetUniversalAdditionalCameraData().requiresColorTexture=true;
  rt=new RenderTexture(W,H,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){enableRandomWrite=true};rt.Create();sync=new Texture2D(1,1,TextureFormat.RGB24,false);cam.targetTexture=rt;
  try{CreateMatchedTrees();TrueTraceRender();Note("PASS");}
  catch(Exception e){Note("FAIL "+e);throw;}
  finally{cam.targetTexture=null;GraphicsSettings.defaultRenderPipeline=oldD;QualitySettings.renderPipeline=oldQ;RenderSettings.fog=oldFog;rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(sync);}
 }
}
