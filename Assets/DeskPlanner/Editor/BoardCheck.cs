using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DeskPlanner.Editor
{
    // Editor-only check. No saved plans are written or loaded into the scene.
    // CLI: -executeMethod DeskPlanner.Editor.BoardCheck.Check (with graphics, no -quit).
    public static class BoardCheck
    {
        const string Key = "DeskPlanner.BoardCheck";
        const string Folder = "Builds/BoardChecks/";
        const string Log = Folder + "result.txt";
        static Planner p;
        static Canvas ui;
        static Camera cam;
        static RenderTexture target;
        static int failed, passed, frames;

        [InitializeOnLoadMethod]
        static void Install()
        {
            EditorApplication.playModeStateChanged -= OnMode;
            EditorApplication.playModeStateChanged += OnMode;
        }

        static bool Idle => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating && !BuildPipeline.isBuildingPlayer;

        [MenuItem("DeskPlanner/Check board models")]
        public static void Check()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
                SessionState.GetBool(Key,false)) return;
            if (!Idle)
            {
                EditorApplication.delayCall -= Check;
                EditorApplication.delayCall += Check;
                return;
            }
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Log, "PENDING. Studio camera, no AR session.\n");
            try
            {
                for (int i=0; i<SceneManager.sceneCount; i++)
                    if (SceneManager.GetSceneAt(i).isDirty)
                        throw new InvalidOperationException("An unsaved scene is open. No changes were made.");
                if (SceneManager.GetActiveScene().path != DeskBuild.ScenePath)
                    EditorSceneManager.OpenScene(DeskBuild.ScenePath,OpenSceneMode.Single);
                if (SceneManager.GetActiveScene().path != DeskBuild.ScenePath)
                    throw new InvalidOperationException("Could not open " + DeskBuild.ScenePath);
                SessionState.SetBool(Key,true);
                Debug.Log("BoardCheck BEGIN");
                EditorApplication.isPlaying=true;
            }
            catch(Exception e)
            {
                SessionState.SetBool(Key,false);
                File.AppendAllText(Log,"FAIL "+e+"\n");
                Debug.LogException(e);
                if(Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        static void OnMode(PlayModeStateChange mode)
        {
            if (!SessionState.GetBool(Key,false)) return;
            if (mode==PlayModeStateChange.EnteredPlayMode)
            {
                failed=passed=frames=0;
                p=Object.FindAnyObjectByType<Planner>();
                if (p && p.UI) p.StartCoroutine(Guard());
                else { Verify(false,"No active Planner or UI"); Finish(); }
            }
            if (mode==PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(Key,false);
                bool ok=File.Exists(Log) && File.ReadLines(Log).LastOrDefault()?.StartsWith("PASS ")==true;
                Debug.Log("BoardCheck EDIT MODE "+(ok?"PASS":"FAIL"));
                if(Application.isBatchMode) EditorApplication.Exit(ok?0:1);
            }
        }

        static void Note(string line) => File.AppendAllText(Log,line+"\n");
        static void Verify(bool ok,string detail)
        {
            if(ok) passed++; else failed++;
            Note((ok?"OK ":"FAIL ")+detail);
        }

        static IEnumerator Guard()
        {
            var steps=Run();
            while(true)
            {
                bool more;
                try { more=steps.MoveNext(); }
                catch(Exception e) { Verify(false,e.ToString()); break; }
                if(!more) break;
                yield return steps.Current;
            }
            Finish();
        }

        static void Release()
        {
            if(cam) cam.targetTexture=null;
            if(target) { target.Release(); Object.Destroy(target); target=null; }
        }

        static void Finish()
        {
            Release();
            string summary=(failed==0?"PASS":"FAIL")+" frames="+frames+" passed="+passed+" failed="+failed;
            Note(summary);
            Debug.Log("BoardCheck "+summary);
            EditorApplication.isPlaying=false;
        }

        static void Size(bool tall)
        {
            Release();
            int w=tall?810:1440, h=tall?1440:810;
            target=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32){antiAliasing=4};
            target.Create();
            cam.targetTexture=target;
            cam.aspect=(float)w/h;
        }

        static Transform Scope()
        {
            if(!p.UI.Modal) return ui.transform;
            var dialog=GameObject.Find("Dialog");
            if(!dialog) throw new InvalidOperationException("Active modal has no Dialog");
            return dialog.transform;
        }

        static string Caption(Button b) => b.GetComponentInChildren<Text>()?.text ?? b.name;
        static Button Find(string caption)
        {
            var buttons=Scope().GetComponentsInChildren<Button>();
            return buttons.FirstOrDefault(b=>Caption(b)==caption) ?? buttons.FirstOrDefault(b=>b.name==caption);
        }
        static bool Shows(string caption) => Scope().GetComponentsInChildren<Button>().Any(b=>Caption(b)==caption);

        static void Click(string caption)
        {
            var button=Find(caption);
            if (!button || !button.IsInteractable())
                throw new InvalidOperationException("Button missing or disabled: "+caption+
                    ". Active controls: "+string.Join(", ",Scope().GetComponentsInChildren<Button>().Select(Caption)));
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
            if(!ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler))
                throw new InvalidOperationException("No pointer handler for "+caption);
            Note("CLICK "+caption);
        }

        static void WriteImage(RenderTexture source,string name)
        {
            var previous=RenderTexture.active;
            var pixels=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=source;
                pixels.ReadPixels(new Rect(0,0,source.width,source.height),0,0);
                pixels.Apply(false);
                File.WriteAllBytes(Folder+name+".png",pixels.EncodeToPNG());
                frames++;
                Note(name+".png "+source.width+"x"+source.height);
            }
            finally { RenderTexture.active=previous; Object.Destroy(pixels); }
        }

        static void Snap(string name,bool model=false)
        {
            Canvas.ForceUpdateCanvases();
            var previous=RenderTexture.active;
            try { cam.Render(); WriteImage(target,name); }
            finally { RenderTexture.active=previous; }
            if(model)
            {
                var views=Scope().GetComponentsInChildren<RawImage>().Where(r=>r.texture is RenderTexture).ToArray();
                Verify(views.Length==1 && ((RenderTexture)views[0].texture).IsCreated(),name+" has one preview texture");
                if(views.Length==1) WriteImage((RenderTexture)views[0].texture,name+"-model");
            }
            var corners=new Vector3[4];
            var outside=Scope().GetComponentsInChildren<Button>().Where(b=>{
                ((RectTransform)b.transform).GetWorldCorners(corners);
                return corners.Any(v=>{
                    Vector2 s=RectTransformUtility.WorldToScreenPoint(cam,v);
                    return s.x < -1 || s.y < -1 || s.x > target.width+1 || s.y > target.height+1;
                });
            }).Select(Caption).ToArray();
            Verify(outside.Length==0,name+" controls inside frame "+string.Join(", ",outside));
        }

        static void Model(int model,string name,Vector3 expected)
        {
            Verify(!p.UI.Modal && p.Data.pcModel==model && p.Data.PcName==name && p.Selected==1,name+" selected");
            Verify(p.Validation.ok && !p.Data.pcOnFloor && p.Data.pcVesa==0,name+" on desk");
            var item=p.Items[1];
            var collider=item.GetComponent<BoxCollider>();
            Vector3 scale=Vector3.Scale(collider.size,item.localScale)*1000;
            Verify(collider.enabled && Vector3.Distance(scale,expected)<.5f,name+" collider XYZ mm "+scale.ToString("F3"));
            Verify(item.GetComponentsInChildren<MeshRenderer>().Any(r=>r.enabled && r.bounds.size.x>.01f),name+" visible mesh");
            Verify(!GameObject.Find("Finish") && !GameObject.Find("Sizes") && !Shows("Разместить ПК") &&
                !Shows("Размеры") && Shows("Модель ПК") && Shows("Зазоры"),name+" board controls only");
            Verify((Find("Крепление")!=null)==(model==1),name+" VESA availability");
            Roundtrip(name);
        }

        static void Roundtrip(string name)
        {
            string json=JsonUtility.ToJson(p.Data);
            var other=JsonUtility.FromJson<Layout>(json);
            Verify(other.IsValid() && JsonUtility.ToJson(other)==json,name+" JSON round trip in memory");
        }

        static void Mounted(int pitch)
        {
            Verify(!p.UI.Modal && p.Data.pcModel==1 && p.Data.pcVesa==pitch && p.Validation.ok,
                "VESA "+pitch+" selected, valid");
            var item=p.Items[1];
            var collider=item.GetComponent<BoxCollider>();
            float side=pitch==75?.090f:.114f;
            Verify(collider.enabled && Vector3.Distance(collider.size,new Vector3(side,.032f,side))<.0005f &&
                Mathf.Abs(collider.center.y-.005f)<.0005f,"VESA "+pitch+" bracket collider "+collider.size.ToString("F4"));
            var point=p.Data.MountedPose();
            Vector3 desired=new Vector3(point.x,p.Data.MountedY,point.z);
            var actual=p.Table.InverseTransformPoint(item.TransformPoint(collider.center));
            var rotation=Quaternion.Euler(0,point.angle,0)*Quaternion.AngleAxis(90,Vector3.right)
                *Quaternion.AngleAxis(180,Vector3.up);
            Verify(Vector3.Distance(actual,desired)<.0005f && Quaternion.Angle(item.localRotation,rotation)<.2f,
                "VESA follows monitor "+actual.ToString("F4")+" expected "+desired.ToString("F4"));
            Roundtrip("VESA "+pitch);
        }

        static IEnumerator Run()
        {
            yield return null; yield return null;
            if(p.AR.Active) throw new InvalidOperationException("Expected studio-only startup");
            int plans=p.Names.Count;
            cam=p.AR.studioCamera;
            ui=GameObject.Find("DeskPlanner UI").GetComponent<Canvas>();
            var scaler=ui.GetComponent<CanvasScaler>();
            if(scaler) scaler.enabled=false;
            Size(false);
            ui.renderMode=RenderMode.ScreenSpaceCamera;
            ui.worldCamera=cam;
            ui.planeDistance=.15f;
            p.Select(1);
            yield return null; yield return null;
            string original=JsonUtility.ToJson(p.Data);
            Click("Модель ПК"); yield return null;
            Click("Repka Pi 5"); yield return null; yield return null;
            Verify(p.UI.Modal && original==JsonUtility.ToJson(p.Data),"preview does not edit tower");
            Snap("pi",true);
            Size(true); yield return null; yield return null;
            Snap("pi-portrait");
            Size(false); yield return null; yield return null;
            Click("Применить"); yield return null; yield return null;
            Model(1,"Repka Pi 5",new Vector3(89,21,58));
            Snap("pi-desk");
            Click("Отменить"); yield return null;
            Verify(original==JsonUtility.ToJson(p.Data) && p.CanRedo,"undo restores original tower");
            Click("Повторить"); yield return null;
            Model(1,"Repka Pi 5",new Vector3(89,21,58));
            Click("Крупный план"); yield return null; yield return null;
            Verify(Shows("Весь стол"),"Pi close-up");
            Snap("pi-top");
            Click("Весь стол"); yield return null;
            var desktop=p.Items[1].localPosition;
            Click("Крепление"); yield return null;
            Snap("mount");
            Click("VESA 75"); yield return null;
            Mounted(75);
            p.UI.ClearNotice();
            yield return null;
            Verify(p.View==4 && Shows("Сзади"),"automatic rear view");
            Snap("rear");
            Click("Крупный план"); yield return null; yield return null;
            Snap("vesa");
            Click("Весь стол"); yield return null;
            var old=p.Items[1].localPosition;
            Click("Влево"); yield return null;
            Verify(Vector3.Distance(old+Vector3.left*.01f,p.Items[1].localPosition)<.0005f,"Pi shifts with display");
            Mounted(75);
            p.Select(0); yield return null;
            var shifted=JsonUtility.ToJson(p.Data);
            Click("+5°"); yield return null;
            Verify(Mathf.Abs(p.Data.items[0].angle-5f)<.1f,"display turns");
            Mounted(75);
            Click("Отменить"); yield return null;
            Verify(shifted==JsonUtility.ToJson(p.Data),"undo turn");
            Mounted(75);
            p.Select(1); yield return null;
            Click("Крепление"); yield return null;
            Click("VESA 100"); yield return null;
            Mounted(100);
            p.UI.ClearNotice();
            Click("Крупный план"); yield return null; yield return null;
            Snap("vesa100");
            Click("Крепление"); yield return null;
            Click("На столе"); yield return null; yield return null;
            Verify(p.Data.pcVesa==0 && Vector3.Distance(p.Items[1].localPosition,desktop)<.0005f,"restored desk position");
            Click("Спереди"); yield return null;
            Click("Модель ПК"); yield return null;
            Click("Mini-ITX"); yield return null; yield return null;
            Snap("mini",true);
            Click("Применить"); yield return null; yield return null;
            Model(2,"Repka 5 Mini-ITX",new Vector3(310,80,300));
            var pc=p.Items[1];
            var enclosure=pc.GetComponent<BoxCollider>().size;
            var bounds=new Bounds(Vector3.up*enclosure.y*.5f,Vector3.zero);
            foreach (var filter in pc.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.name=="Contact shadow") continue;
                var m=pc.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                foreach(var vertex in filter.sharedMesh.vertices) bounds.Encapsulate(m.MultiplyPoint3x4(vertex));
            }
            Verify(bounds.min.y>=-.0005f && bounds.max.y<=enclosure.y+.0005f &&
                   Mathf.Abs(bounds.center.x)+bounds.extents.x<=enclosure.x*.5f+.0005f &&
                   Mathf.Abs(bounds.center.z)+bounds.extents.z<=enclosure.z*.5f+.0005f,
                   "case fits its placement box "+bounds.ToString("F4"));
            Verify(bounds.size.x>.298f && bounds.size.z>.288f && bounds.size.y>.075f,
                   "full case geometry visible");
            Verify(Shows("Крупный план") && !Shows("Крепление"),"case has desk controls");
            Click("Крупный план"); yield return null; yield return null;
            Snap("minitop");
            Size(true); yield return null; yield return null;
            Snap("mini-portrait");
            Click("Спереди"); yield return null; yield return null;
            Snap("mini-desk-portrait");
            Click("Модель ПК"); yield return null; yield return null;
            Snap("mini-dialog-portrait");
            Click("Корпус"); yield return null;
            Click("Применить"); yield return null; yield return null;
            Verify(!p.UI.Modal && p.Data.pcModel==0 && p.Data.pcVesa==0 &&
                Shows("Размеры") && Shows("Разместить ПК") && !Shows("Крупный план"),"tower controls restored");
            Verify(p.Names.Count==plans && !p.AR.Active,"plan list unchanged and studio-only run");
            Snap("tower-portrait");
        }
    }
}
