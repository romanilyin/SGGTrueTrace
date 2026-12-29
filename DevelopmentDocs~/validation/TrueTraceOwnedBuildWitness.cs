using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using TrueTrace;
using Object=UnityEngine.Object;
using Debug=UnityEngine.Debug;

public static class TrueTraceOwnedBuildWitness {
 static string output;
 static void Note(string s){File.AppendAllText(Path.Combine(output,"receipt.txt"),s+"\n");Debug.Log("TT owner QA "+s);}
 static void Require(bool ok,string s){if(!ok)throw new Exception(s);}
 static ParentObject Owner(Transform parent,Mesh mesh,Material[] mats,string name,Vector3 position){
  var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.position=position;
  g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterials=mats;
  var po=g.AddComponent<ParentObject>();g.AddComponent<RayTracingObject>();return po;
 }
 static void Instance(Transform parent,ParentObject po,string name,Vector3 position){
  var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.position=position;g.AddComponent<InstancedObject>().InstanceParent=po;
 }
 static void ExposureNative(Camera cam){
   var s=ScriptableObject.CreateInstance<TTSettings>();
   s.ExposureMode=TTSettings.ManualExposureMode.PhysicalCamera;
   cam.aperture=4f;cam.shutterSpeed=1f/16f;cam.iso=100;
   float ev=TTSettings.ComputeEV100(cam.aperture,cam.shutterSpeed,cam.iso);
   Require(Mathf.Abs(ev-8)<.001f,"EV100 physical formula");
   var pp=new TTPostProcessing();
   var rt=new RenderTexture(37,23,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){enableRandomWrite=true,useMipMap=true,autoGenerateMips=false};rt.Create();
   var px=new Texture2D(37,23,TextureFormat.RGBAFloat,false,true);
   var values=new List<float>();
   for(int i=-1;i<=1;i++){
    s.ExposureMode=TTSettings.ManualExposureMode.EV100;s.ManualEV100=8+i;
    RenderTexture.active=rt;GL.Clear(false,true,new Color(30,18,6,.75f));RenderTexture.active=null;
    using(var c=new CommandBuffer()){pp.ExecuteAutoExpose(ref rt,s.ResolveExposureMultiplier(cam),c,false);Graphics.ExecuteCommandBuffer(c);}
    RenderTexture.active=rt;px.ReadPixels(new Rect(0,0,37,23),0,0);px.Apply();RenderTexture.active=null;
    float expected=30*s.ResolveExposureMultiplier(cam);var colors=px.GetPixels();
    Require(colors.All(v=>Mathf.Abs(v.r-expected)<.00015f&&Mathf.Abs(v.a-.75f)<.00015f),"GPU exposure or alpha mismatch "+i+" actual "+colors[0]);
    values.Add(colors[0].r);
   }
   Require(Mathf.Abs(values[0]/values[1]-2)<.0001f&&Mathf.Abs(values[1]/values[2]-2)<.0001f,"one stop must double/halve linear");
   Note("EV100 f4/1-16s/ISO100 = "+ev+"; 37x23 real GPU pre-tone EV7/8/9="+string.Join(",",values)+" alpha untouched, PASS");
   pp.ClearAll();rt.Release();Object.DestroyImmediate(rt);Object.DestroyImmediate(px);Object.DestroyImmediate(s);
 }
 public static void Run(){ Unity.Collections.NativeLeakDetection.Mode=Unity.Collections.NativeLeakDetectionMode.EnabledWithStackTrace;
  var args=Environment.GetCommandLineArgs();output=args[Array.IndexOf(args,"-ttOwnerOut")+1];Directory.CreateDirectory(output);
  try {
   Note(Application.unityVersion+" "+SystemInfo.graphicsDeviceType+" "+SystemInfo.graphicsDeviceName);
   var data=AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/_NvidiaForestReference/NVIDIA-Measured-Source-Terrain.asset");Require(data!=null,"Missing exact source terrain");
   var parts=data.treePrototypes.SelectMany(p=>p.prefab.GetComponent<LODGroup>().GetLODs()[0].renderers).Where(r=>r.GetComponent<MeshFilter>()?.sharedMesh).GroupBy(r=>r.GetComponent<MeshFilter>().sharedMesh).Select(g=>g.First()).Take(4).ToArray();
   Require(parts.Length==4,"Need four source meshes");
   EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
   EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(),"Assets/_NvidiaForestReference/LightingProbe/OwnerWitness.unity");
   var root=new GameObject("Scene");var storage=new GameObject("InstancedStorage");var inst=storage.AddComponent<InstancedManager>();var am=root.AddComponent<AssetManager>();
   var owners=new List<ParentObject>();var prototypes=new List<ParentObject>();
   for(int i=0;i<4;i++){var m=parts[i].GetComponent<MeshFilter>().sharedMesh;var mats=parts[i].sharedMaterials;Note("mesh "+m.name+" vertices="+m.vertexCount+" triangles="+m.GetIndexCount(0)/3);owners.Add(Owner(root.transform,m,mats,"standalone"+i,new Vector3(i*5-8,0,0)));prototypes.Add(Owner(storage.transform,m,mats,"prototype"+i,Vector3.zero));for(int j=0;j<3;j++)Instance(root.transform,prototypes[i],"instance"+i+"_"+j,new Vector3(i*5-8,0,5+j*5));}
   var camera=new GameObject("Camera");camera.tag="MainCamera";var cam=camera.AddComponent<Camera>();cam.enabled=false;cam.transform.position=new Vector3(12,9,-18);cam.transform.LookAt(new Vector3(0,4,7));cam.nearClipPlane=.1f;cam.farClipPlane=500;cam.fieldOfView=55;
   var l=new GameObject("Sun");var sun=l.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=2;l.transform.rotation=Quaternion.Euler(38,-30,0);var rl=l.AddComponent<RayTracingLights>();rl.IsMainSun=true;rl.Init();
   var master=root.AddComponent<RayTracingMaster>();master.HDRPorURPRenderInScene=true;master.LoadTT();var settings=master.LocalTTSettings;
   settings.RenderScale=1;settings.bouncecount=3;settings.SamplesPerFrame=1;settings.Accumulate=true;settings.UseReSTIRGI=false;settings.DenoiserMethod=0;settings.MainDesiredRes=1024;settings.Exposure=1;settings.PPExposure=false;settings.PPToneMap=true;settings.BackgroundIntensity=new Vector2(.48f,.48f);settings.DoTLASUpdates=true;settings.MaxSampCount=32;
   var rt=new RenderTexture(640,360,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear){enableRandomWrite=true};rt.Create();cam.targetTexture=rt;master.TossCamera(cam);master.Start2();
   // Re-enter build while the first cohort may still be active, then drive actual runtime promotion.
   var first=prototypes.Concat(owners).Select(p=>p.AsyncTask).Where(t=>t!=null).ToArray();Note("first admitted owner tasks "+first.Length);
   am.BuildCombined();var second=prototypes.Concat(owners).Select(p=>p.AsyncTask).Where(t=>t!=null).ToArray();Note("after reinit admitted pending tasks "+second.Length);
   Require(Task.WaitAll(first,30000),"old tasks timeout");Require(Task.WaitAll(second,30000),"new tasks timeout");
   Require(prototypes.Concat(owners).All(p=>p.HasBuildResult),"missing owned output");
   // Build queues are now free to change by normal promotion; instance readiness must be render-admitted.
   Require(prototypes.Select(p=>p.AggTriangles.Length).SequenceEqual(owners.Select(p=>p.AggTriangles.Length)),"prototype source triangles mismatch");
   Note("owned outputs 8/8; actual triangles "+string.Join(",",owners.Select(p=>p.AggTriangles.Length))+"; pending counters "+am.RunningTasks+"/"+inst.RunningTasks);
   var sw=Stopwatch.StartNew();var samples=new List<double>();int previous=-1,frames=0;
   var pixel=new Texture2D(640,360,TextureFormat.RGB24,false);
   while(sw.Elapsed.TotalSeconds<90&&RayTracingMaster.SampleCount<12){
    var t=Stopwatch.StartNew();using(var cmd=new CommandBuffer()){master.TossCamera(cam);master.RenderImage(rt,cmd);Graphics.ExecuteCommandBuffer(cmd);}
    RenderTexture.active=rt;pixel.ReadPixels(new Rect(0,0,1,1),0,0);pixel.Apply();RenderTexture.active=null;t.Stop();
    if(RayTracingMaster.SampleCount>previous&&previous>=3)samples.Add(t.Elapsed.TotalMilliseconds);previous=RayTracingMaster.SampleCount;
    if(++frames%10==0)Note("frame "+frames+" samples "+previous+" queues "+am.RenderQue.Count+"/"+inst.RenderQue.Count+"/"+am.InstanceRenderQue.Count+" counters "+am.RunningTasks+"/"+inst.RunningTasks);
    Thread.Sleep(10);
   }
   Require(am.RenderQue.Count==4&&inst.RenderQue.Count==4&&am.InstanceRenderQue.Count==12,"queue admission mismatch "+am.RenderQue.Count+"/"+inst.RenderQue.Count+"/"+am.InstanceRenderQue.Count);
   Require(RayTracingMaster.SampleCount>=8,"samples did not advance");
   RenderTexture.active=rt;pixel.ReadPixels(new Rect(0,0,640,360),0,0);pixel.Apply();RenderTexture.active=null;
   var pixels=pixel.GetPixels32();var count=pixels.Select(p=>(p.r,p.g,p.b)).Distinct().Count();Require(count>64,"actual output lacks variation");
   File.WriteAllBytes(Path.Combine(output,"TrueTrace-native.png"),pixel.EncodeToPNG());Note("PASS samples="+RayTracingMaster.SampleCount+" colors="+count+" timed="+samples.Count); ExposureNative(cam);
  } catch(Exception e){Note("FAIL "+e);throw;}
 }
}
