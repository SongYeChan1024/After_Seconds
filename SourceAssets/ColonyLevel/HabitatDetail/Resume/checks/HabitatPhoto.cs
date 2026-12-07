using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
public static class HabitatPhoto{
    static readonly string W=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","work"), S=Path.Combine(Path.GetTempPath(),"AS-Habitat-Detail-20261207","Screenshots");
    [Serializable] public class View {public string name;public Vector3 eye,aim;public float fov;}
    static View ReadView(string row){
        string[] fields=row.Split('\t');
        float Number(string value)=>float.Parse(value,System.Globalization.CultureInfo.InvariantCulture);
        Vector3 Position(string value){
            string[] xyz=value.Trim('(',')').Split(',');
            return new Vector3(Number(xyz[0]),Number(xyz[1]),Number(xyz[2]));
        }
        return new View{name=fields[0],eye=Position(fields[1]),aim=Position(fields[2]),fov=Number(fields[3])};
    }
    public static System.Threading.Tasks.Task<string> Before()=>Run("before");public static System.Threading.Tasks.Task<string> After()=>Run("after");
    static async System.Threading.Tasks.Task<string> Run(string tag){
        if(EditorApplication.isPlaying||Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))throw new Exception("Need saved edit scene");
        var setup=EditorSceneManager.GetSceneManagerSetup();var rt=RenderTexture.GetTemporary(864,540,24,RenderTextureFormat.ARGB32);var tex=new Texture2D(864,540,TextureFormat.RGB24,false);tex.hideFlags=HideFlags.HideAndDontSave;var old=RenderTexture.active;
        try{var sc=EditorSceneManager.OpenScene("Assets/Afrer_Seconds/01.Scenes/Stage/SubjectHabitat.unity");var root=sc.GetRootGameObjects().Select(x=>x.transform).First(t=>t.Find("Rooms"));Physics.SyncTransforms();
            EditorApplication.QueuePlayerLoopUpdate();await System.Threading.Tasks.Task.Delay(250);var plan=ColonyBuilder.ReadPlan();
            var entries=new List<string>();
            var views=tag=="before"?Make(root,plan).ToArray():File.ReadAllLines(Path.Combine(W,"eye-captures-before.tsv")).Select(ReadView).ToArray();
            var go=new GameObject("Habitat temporary eye camera");var c=go.AddComponent<Camera>();c.enabled=false;c.aspect=864f/540;c.nearClipPlane=.055f;c.farClipPlane=120;c.clearFlags=CameraClearFlags.Skybox;c.useOcclusionCulling=false;c.allowHDR=true;c.GetUniversalAdditionalCameraData().renderPostProcessing=true;
            foreach(var v in views){c.transform.SetPositionAndRotation(v.eye,Quaternion.LookRotation(v.aim-v.eye));c.fieldOfView=v.fov;
                RenderPipeline.SubmitRenderRequest(c,new UniversalRenderPipeline.SingleCameraRequest{destination=rt});RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,864,540),0,0);tex.Apply(false);
                var a=tex.GetPixels32();double sum=0,sq=0;int n=0;for(int i=12;i<a.Length;i+=59){var x=a[i];float y=(x.r+x.g+x.b)/3f;sum+=y;sq+=y*y;n++;}
                var mean=sum/n;var dev=Math.Sqrt(Math.Max(0,sq/n-mean*mean));if(mean<4||dev<3)throw new Exception("Invalid camera "+v.name+" mean="+mean+" deviation="+dev);var bytes=tex.EncodeToJPG(77);File.WriteAllBytes(Path.Combine(S,tag+"-"+v.name+".jpg"),bytes);
                entries.Add(v.name+"\t"+v.eye.ToString("F3")+"\t"+v.aim.ToString("F3")+"\t"+v.fov+"\t"+mean.ToString("F1")+"\t"+dev.ToString("F1")+"\t"+bytes.Length);}
            File.WriteAllLines(Path.Combine(W,"eye-captures-"+tag+".tsv"),entries);UnityEngine.Object.DestroyImmediate(go);
            return entries.Count+" fixed eye captures, "+S;
        }finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(tex);EditorSceneManager.RestoreSceneManagerSetup(setup);}
    }
    static bool Floor(Vector3 v,out Vector3 eye){eye=default;
        foreach(var h in Physics.RaycastAll(v+Vector3.up*1.05f,Vector3.down,2.4f,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>Mathf.Abs(h.point.y-v.y))){if(h.normal.y<.72f||!(h.collider.name=="Vault and slab"||h.collider.name=="Lined bore and service rails"))continue;
            if(Physics.CheckCapsule(h.point+Vector3.up*.31f,h.point+Vector3.up*1.48f,.25f,~0,QueryTriggerInteraction.Ignore))continue;eye=h.point+Vector3.up*1.62f;return true;}return false;}
    static Bounds BoundsOf(Transform t){var rs=t.GetComponentsInChildren<Renderer>().Where(r=>r.enabled&&r.bounds.size.sqrMagnitude>.0005f).ToArray();if(rs.Length==0)return new Bounds(t.position,Vector3.one);var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);return b;}
    static float Clear(Vector3 eye,Vector3 aim,Transform subject){
        var delta=aim-eye;if(delta.sqrMagnitude<.10f)return -100;
        foreach(var h in Physics.RaycastAll(eye,delta.normalized,delta.magnitude-.12f,~0,QueryTriggerInteraction.Ignore).OrderBy(x=>x.distance)){
            if(subject&&h.collider.transform.IsChildOf(subject))return 1;
            return Mathf.Clamp01(h.distance/delta.magnitude)-1.8f;}
        return 1;
    }
    delegate bool MeshRay(Ray ray,Mesh m,Matrix4x4 world,out RaycastHit h);
    static readonly MeshRay Intersect=(MeshRay)Delegate.CreateDelegate(typeof(MeshRay),typeof(HandleUtility).GetMethod("IntersectRayMesh",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Static,null,new[]{typeof(Ray),typeof(Mesh),typeof(Matrix4x4),typeof(RaycastHit).MakeByRefType()},null));
    static MeshRenderer[] activeRoomMeshes;
    static float SampleVisible(Transform target,Vector3 eye,Vector3 position){
        var vector=position-eye;var dist=vector.magnitude;var ray=new Ray(eye,vector/dist);float nearest=dist+.25f;Transform found=null;
        foreach(var r in activeRoomMeshes){if(!r.bounds.IntersectRay(ray,out var n)||n>nearest||!r.TryGetComponent<MeshFilter>(out var f)||!f.sharedMesh)continue;
            if(Intersect(ray,f.sharedMesh,r.localToWorldMatrix,out var hit)&&hit.distance<nearest){found=r.transform;nearest=hit.distance;}}
        return !found||found.IsChildOf(target)||nearest>dist-.10f?1:Mathf.Clamp01(nearest/dist)-1.6f;
    }
    static View Role(string key,Transform target,float floorY,float wanted,Vector3 bias,float fov){
        var b=BoundsOf(target);var aim=b.center;aim.y=Mathf.Clamp(aim.y,floorY+.52f,floorY+1.88f);
        var look=Vector3.ProjectOnPlane(bias,Vector3.up).normalized;if(look.sqrMagnitude<.1f)look=Vector3.back;float max=-99999;View best=null;
        foreach(float scale in new[]{1f,.79f,1.23f,1.61f})foreach(float a in new[]{28f,-32f,0f,55f,-65f,90f,-90f,122f,-130f,160f,180f}){
            var offset=Quaternion.Euler(0,a,0)*look*wanted*scale;var seed=aim+offset;seed.y=floorY;
            if(!Floor(seed,out var eye))continue;var side=Vector3.Cross(Vector3.up,(aim-eye).normalized);
            float qs=Clear(eye,aim,target)*5+Clear(eye,aim+side*.42f,target)+Clear(eye,aim-side*.42f,target)-Mathf.Abs(scale-1)-Mathf.Abs(Mathf.Abs(a)-30)*.0025f;
            float span=Mathf.Clamp(b.extents.magnitude*.55f,.16f,1.45f);foreach(float xy in new[]{-.82f,-.44f,0f,.44f,.82f})qs+=SampleVisible(target,eye,aim+side*(xy*span))*2+SampleVisible(target,eye,aim+side*(xy*span)+Vector3.up*.24f);if(qs<=max)continue;max=qs;best=new View{name=key,eye=eye,aim=aim,fov=fov};}
        if(best==null)throw new Exception("No standing eye for "+key);return best;}
    static IEnumerable<View> Make(Transform root,ColonyPlan plan){
        foreach(Transform r in root.Find("Rooms")){activeRoomMeshes=r.GetComponentsInChildren<MeshRenderer>().Where(x=>x.enabled&&x.gameObject.activeInHierarchy).ToArray();var id=r.name.Split(' ')[0];var room=plan.rooms.Single(z=>z.id==id);var g=r.GetComponentsInChildren<Transform>(true);
            var furn=r.Find("Furnishings");var loc=furn?furn.Cast<Transform>().FirstOrDefault():null;
            string[] selector=id=="H06"?new[]{"MealPass","Tray rest","ObservationPod"}:id=="H01"?new[]{"IntakeDialScale","Check-in bench"}:id=="R01"?new[]{"Staff clearance","Handoff","Check-in"}:id=="X01"?new[]{"Trial preparation bench 02","Trial preparation bench 01","East test station"}:new[]{"SeatFinal","Laundry line"};
            if(id=="H02")selector=new[]{"OD_SealedMealInspection"};
            var focus=selector.Select(x=>g.FirstOrDefault(v=>v.name.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0&&v.GetComponentsInChildren<MeshRenderer>().Length>0)).FirstOrDefault(x=>x);
            if(!focus)focus=loc?loc:r.Find("Interior rooms").GetChild(0);
            var aim=r.position+room.doors[0].at*(-.11f)+Vector3.up*1.4f;float best=-99999;View overview=null;
            foreach(var md in room.doors)foreach(float f in new[]{.79f,.65f,.48f})foreach(float shift in new[]{0f,.8f,-.8f,1.65f,-1.65f}){var seed=r.position+md.at*f+Vector3.Cross(Vector3.up,md.direction).normalized*shift;if(!Floor(seed,out var e))continue;
                var side=Vector3.Cross(Vector3.up,(aim-e).normalized);float sc=0;foreach(float spread in new[]{-3f,-1.5f,0,1.5f,3f})sc+=Clear(e,aim+side*spread,null);sc+=f*.35f;
                if(sc<=best)continue;best=sc;overview=new View{name=id+"-room",eye=e,aim=aim,fov=72};}
            if(overview==null)throw new Exception("No wide eye "+id);yield return overview;
            var b=BoundsOf(focus);yield return Role(id+"-use",focus,room.pos.y,Mathf.Clamp(b.extents.magnitude*1.65f,2.3f,5.3f),r.position-focus.position,57);
            var themed=new List<string>();
            if(id=="H01"||id=="R01")themed.Add("Duffel");
            if(id=="H01"||id=="H08")themed.Add("IntakeDialScale");
            if(id=="H02"||id=="H09")themed.Add("PortionLadleStand");
            if(id=="H03"||id=="H04"||id=="H07")themed.Add("WashCaddy");
            if(id=="X01")themed.Add("MeterCase");
            if(id=="H05")themed.Add("S1_Slippers");
            if(id=="H06")themed.Add("B5_IsolationMonitoringConsole");if(id=="H06")themed.Add("DualFoodHatch_Visual");
            if(id=="H08")themed.Add("S1_VitalMonitor");
            if(id=="H06"||id=="H08")themed.Add("U06_WallVentGrille");
            if(id=="H08")themed.Add("U07_PressureGauge");
            foreach(var name in themed){var actor=g.FirstOrDefault(x=>x.name==name&&x.GetComponentsInChildren<MeshRenderer>().Length>0);if(!actor)continue;float dist=Mathf.Clamp(BoundsOf(actor).extents.magnitude*1.94f,1.42f,3.2f);yield return Role(id+"-asset-"+name,actor,room.pos.y,dist,r.position-actor.position,45);}
            if(id=="H07"){int q=0;foreach(var basin in g.Where(x=>x.name=="RD_DoubleWashSink")){q++;yield return Role("H07-basin-"+q,basin,room.pos.y,2.15f,r.position-basin.position,52);yield return Role("H07-basin-front-"+q,basin,room.pos.y,2.2f,Vector3.forward,53);}}
            if(id=="X01"){var station=g.FirstOrDefault(a=>a.name=="Trial preparation bench 04");if(station)yield return Role("X01-procedure",station,room.pos.y,3.8f,r.position-station.position,61);}
            if(id=="H02"){int i=0;foreach(var station in g.Where(x=>x.name=="OD_SealedMealInspection"&&x.parent.name.StartsWith("Serving queue")))yield return Role("H02-inspection-"+(++i),station,room.pos.y,4.1f,station.forward,61);}
            foreach(var door in r.GetComponentsInChildren<ColonySecurityDoor>()){var mid=door.transform.position;var aimDoor=mid+Vector3.up*1.71f;var f=door.transform.forward;var right=door.transform.right;View dv=null;
                foreach(float dist in new[]{3.5f,4.6f,5.7f,2.4f})foreach(float offset in new[]{1.05f,-1.05f,0f,2.05f,-2.05f}){
                    if(dv!=null)continue;if(Floor(mid-f*dist+right*offset,out var ey)&&Clear(ey,aimDoor,door.transform)>.0f)dv=new View{name="door-"+door.StationId,eye=ey,aim=aimDoor,fov=72};}
                if(dv!=null)yield return dv;}
        }
        foreach(Transform bore in root.Find("Passages")){
            var ids=bore.name.Split('-');var lk=plan.links.FirstOrDefault(x=>ids.Length==2&&((x.a==ids[0]&&x.b==ids[1])||(x.a==ids[1]&&x.b==ids[0])));if(lk==null||lk.points.Length<2)continue;
            var pts=lk.points;int pick=Math.Max(0,pts.Length/2-1);var start=pts[pick];var end=pts[Math.Min(pick+2,pts.Length-1)];var dir=Vector3.ProjectOnPlane(end-start,Vector3.up).normalized;
            foreach(float dx in new[]{.34f,-.34f,0f}){var seed=start+Vector3.Cross(Vector3.up,dir)*dx;if(!Floor(seed,out var eye))continue;yield return new View{name="tunnel-"+bore.name,eye=eye,aim=eye+dir*5+Vector3.up*.03f,fov=71};break;}
        }
    }
}
