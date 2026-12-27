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

        static void Desktop(int model,string context)
        {
            var display=p.Items[0].GetComponentsInChildren<MeshRenderer>()
                .SingleOrDefault(r=>r.enabled && r.name=="Display "+p.Data.size);
            var props=new MaterialPropertyBlock();
            if(display) display.GetPropertyBlock(props);
            Verify(display && props.GetFloat("_DesktopModel")==model &&
                (model==0 ? props.GetTexture("_Desktop")==null :
                    props.GetTexture("_Desktop") && props.GetTexture("_DesktopLabels")),context+" monitor desktop "+model);
        }

        static IEnumerator DesktopView(int model,string name)
        {
            var original=JsonUtility.ToJson(p.Data);
            p.SetSize(32); yield return null;
            Verify(p.Data.size==32 && p.Validation.ok,name+" resized monitor");
            Desktop(model,name+" resize");
            // Fold the real inspector so its selection label does not cover the screen.
            p.Select(1); p.Orbit(-10f,13f);
            Click("Скрыть"); yield return null; yield return null;
            Snap(name);
            Click("Настроить"); yield return null;
            p.SetView(0);
            Verify(p.SetMonitorArm(true),name+" attach monitor arm");
            yield return null;
            Desktop(model,name+" arm");
            p.Undo(); yield return null;
            p.Undo(); yield return null;
            Verify(original==JsonUtility.ToJson(p.Data),name+" original stand and size restored");
            Desktop(model,name+" undo monitor changes");
        }

        static void Model(int model,string name,Vector3 expected)
        {
            Verify(!p.UI.Modal && p.Data.pcModel==model && p.Data.PcName==name && p.Selected==1,name+" selected");
            Desktop(model,name);
            Verify(p.Validation.ok && !p.Data.pcOnFloor && p.Data.pcVesa==0,name+" on desk");
            var item=p.Items[1];
            var collider=item.GetComponent<BoxCollider>();
            Vector3 scale=Vector3.Scale(collider.size,item.localScale)*1000;
            Verify(collider.enabled && Vector3.Distance(scale,expected)<.5f,name+" collider XYZ mm "+scale.ToString("F3"));
            Verify(item.GetComponentsInChildren<MeshRenderer>().Any(r=>r.enabled && r.bounds.size.x>.01f),name+" visible mesh");
            Verify(!GameObject.Find("Finish") && !GameObject.Find("Sizes") &&
                Shows("Разместить ПК")== (model!=1) && Shows("Корпус")== (model!=1) &&
                !Shows("Размеры") && Shows("Модель ПК") && Shows("Зазоры") && Shows("Крупный план"),name+" PC controls");
            Verify((Find("Крепление")!=null)==(model==1),name+" VESA availability");
            Verify(p.Data.pcFace==0 && p.Data.pcOpen==(model==2),name+" default face and lid");
            Roundtrip(name);
        }

        static readonly string[] Faces = {"Дно","Верх","Левая","Правая","Передняя","Задняя"};
        static readonly Vector3[] Down = {Vector3.down,Vector3.up,Vector3.left,Vector3.right,Vector3.back,Vector3.forward};
        static readonly Vector3 MiniSize = new Vector3(80,300,310);
        static readonly Vector3 TowerSize = new Vector3(220,450,440);

        static int VisibleVertices() => p.Items[1].GetComponentsInChildren<MeshFilter>()
            .Where(m=>m.name!="Contact shadow" && m.GetComponent<MeshRenderer>().enabled)
            .Sum(m=>m.sharedMesh.vertexCount);

        static void Pose(int model,int face,bool open,bool floor)
        {
            var data=p.Data;
            var item=p.Items[1];
            var box=item.GetComponent<BoxCollider>();
            var upright=model==2?MiniSize:TowerSize;
            var label=data.PcName+" "+Faces[face]+(open?" open":" closed")+(floor?" floor":" desk");
            Verify(!p.UI.Modal && p.Validation.ok && data.pcModel==model && data.pcFace==face &&
                data.pcOpen==open && data.pcOnFloor==floor && data.pcVesa==0,label+" state");
            Verify(box.enabled && Vector3.Distance(Vector3.Scale(box.size,item.localScale)*1000,upright)<.5f,
                label+" unrotated box size");
            Verify(Vector3.Dot(item.localRotation*Down[face],Vector3.down)>.9999f,label+" supporting face");
            var expected=face<2?upright:face<4?new Vector3(upright.y,upright.x,upright.z)
                :new Vector3(upright.x,upright.z,upright.y);
            var physical=new Vector3(data.Mm(1,0),data.Mm(1,2),data.Mm(1,1));
            Verify(Vector3.Distance(physical,expected)<.5f,label+" layout dimensions");
            var pose=data.items[1];
            var center=new Vector3(pose.x,(floor?-.75f:0)+expected.y*.0005f,pose.z);
            var local=p.Table.worldToLocalMatrix*item.localToWorldMatrix;
            Verify(Vector3.Distance(local.MultiplyPoint3x4(box.center),center)<.0005f,label+" contact height and centre");
            var aligned=Matrix4x4.Rotate(Quaternion.Euler(0,-pose.angle,0))*local;
            var envelope=new Bounds(aligned.MultiplyPoint3x4(box.center),Vector3.zero);
            for(int j=0;j<8;j++)
            {
                var sign=new Vector3((j&1)==0?-1:1,(j&2)==0?-1:1,(j&4)==0?-1:1);
                envelope.Encapsulate(aligned.MultiplyPoint3x4(box.center+Vector3.Scale(box.size,sign)*.5f));
            }
            Verify(Vector3.Distance(envelope.size*1000,expected)<.5f,label+" rotated dimensions");
            Roundtrip(label);
        }

        static IEnumerator CaseChecks(int model)
        {
            bool mini=model==2, wasOpen=mini;
            string prefix=mini?"mini":"tower";
            Pose(model,0,wasOpen,false);
            int before=VisibleVertices();
            var initial=JsonUtility.ToJson(p.Data);
            Click("Корпус"); yield return null;
            Verify(Faces.All(Shows) && Shows("Открыт") && Shows("Закрыт"),prefix+" six sides and two lid states");
            Click(wasOpen?"Закрыт":"Открыт"); yield return null;
            Verify(initial==JsonUtility.ToJson(p.Data) && VisibleVertices()==before,prefix+" preview isolated");
            Snap(prefix+"-case-dialog");
            Click("Применить"); yield return null; yield return null;
            Pose(model,0,!wasOpen,false);
            int after=VisibleVertices();
            Verify(before>0 && after>0 && before!=after,prefix+" panel mesh changes "+before+" -> "+after);
            var changed=JsonUtility.ToJson(p.Data);
            Click("Отменить"); yield return null;
            Verify(initial==JsonUtility.ToJson(p.Data) && VisibleVertices()==before,prefix+" undo panel mesh");
            Click("Повторить"); yield return null;
            Verify(changed==JsonUtility.ToJson(p.Data) && VisibleVertices()==after,prefix+" redo panel mesh");
            Click("Крупный план"); yield return null; yield return null;
            Snap(mini?"mini-closed":"tower-open");
            Click("Весь стол"); yield return null;
            Click("Разместить ПК"); yield return null;
            Verify(Shows("Размеры")==(!mini),prefix+" tower-only dimension editor");
            Click(mini?"Рядом слева":"Рядом справа"); yield return null;
            p.Nudge(mini?-12:12,0); yield return null;
            Pose(model,0,!wasOpen,true);
            for(int i=1;i<=6;i++)
            {
                int face=i%6;
                var previous=JsonUtility.ToJson(p.Data);
                Click("Корпус"); yield return null;
                Click(Faces[face]); yield return null;
                Verify(previous==JsonUtility.ToJson(p.Data),prefix+" pending face "+face);
                Click("Применить"); yield return null; yield return null;
                Pose(model,face,!wasOpen,true);
                if(face==2)
                {
                    var tilted=JsonUtility.ToJson(p.Data);
                    Click("Отменить"); yield return null;
                    Verify(JsonUtility.ToJson(p.Data)==previous,prefix+" undo orientation");
                    Pose(model,1,!wasOpen,true);
                    Click("Повторить"); yield return null;
                    Verify(JsonUtility.ToJson(p.Data)==tilted,prefix+" redo orientation");
                    Pose(model,2,!wasOpen,true);
                    p.UI.ClearNotice();
                    Snap(prefix+"-side-floor");
                }
            }
            Click("Разместить ПК"); yield return null;
            Click("На стол"); yield return null; yield return null;
            Pose(model,0,!wasOpen,false);
            Snap(prefix+"-returned");
        }

        static void Roundtrip(string name)
        {
            string json=JsonUtility.ToJson(p.Data);
            var other=JsonUtility.FromJson<Layout>(json);
            Verify(other.IsValid() && JsonUtility.ToJson(other)==json,name+" JSON round trip in memory");
        }

        static void Mounted(int pitch)
        {
            Desktop(1,"VESA "+pitch);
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
            var saved=new Layout { pcModel=2 };
            saved.items[1]=new ItemPose(.415f,.12f,0);
            Planner.MigrateCase(saved);
            Verify(saved.IsValid() && saved.pcFace==3 && saved.pcOpen &&
                Mathf.Abs(saved.items[1].angle+90)<.01f && saved.Mm(1,0)==300 && saved.Mm(1,1)==310,
                "previous horizontal Mini retains orientation and footprint");
            var legacyTower=new Layout();
            string legacy=JsonUtility.ToJson(legacyTower);
            Planner.MigrateCase(legacyTower);
            Verify(legacy==JsonUtility.ToJson(legacyTower),"legacy tower unchanged");
            var small=new Layout { pcModel=2 };
            small.items[1]=new ItemPose(.50f,0);
            Planner.MigrateCase(small);
            Verify(small.IsValid() && small.pcModel==2 && small.pcFace==0,
                "former bare board switches to upright case when short of space");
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
            Model(2,"Repka 5 Mini-ITX",MiniSize);
            Pose(2,0,true,false);
            Snap("mini-start");
            var miniScreen=DesktopView(2,"desktop-mini");
            while(miniScreen.MoveNext()) yield return miniScreen.Current;
            Click("Модель ПК"); yield return null;
            Click("Repka Pi 5"); yield return null; yield return null;
            Verify(p.UI.Modal && original==JsonUtility.ToJson(p.Data),"preview does not edit Mini-ITX");
            Desktop(2,"Pi preview retains Mini-ITX");
            Snap("pi",true);
            Size(true); yield return null; yield return null;
            Snap("pi-portrait");
            Size(false); yield return null; yield return null;
            Click("Применить"); yield return null; yield return null;
            Model(1,"Repka Pi 5",new Vector3(89,21,58));
            Snap("pi-desk");
            var piScreen=DesktopView(1,"desktop-pi");
            while(piScreen.MoveNext()) yield return piScreen.Current;
            Click("Отменить"); yield return null;
            Verify(original==JsonUtility.ToJson(p.Data) && p.CanRedo,"undo restores original Mini-ITX");
            Desktop(2,"undo Pi");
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
            Model(2,"Repka 5 Mini-ITX",MiniSize);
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
            Verify(bounds.size.x>.074f && bounds.size.z>.296f && bounds.size.y>.286f,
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
            Click("Применить"); yield return null; yield return null;
            Size(false); yield return null; yield return null;
            var mini=CaseChecks(2);
            while(mini.MoveNext()) yield return mini.Current;
            Click("Модель ПК"); yield return null;
            Click("Башня"); yield return null; yield return null;
            Snap("tower-dialog",true);
            Click("Применить"); yield return null; yield return null;
            Model(0,"Системный блок",TowerSize);
            var tower=CaseChecks(0);
            while(tower.MoveNext()) yield return tower.Current;
            Size(true); yield return null; yield return null;
            Snap("tower-portrait");
            Click("Сбросить"); yield return null;
            Click("Сбросить"); yield return null; yield return null;
            Verify(original==JsonUtility.ToJson(p.Data),"reset restores initial open upright Mini-ITX");
            p.Select(1); yield return null;
            Model(2,"Repka 5 Mini-ITX",MiniSize);
            Pose(2,0,true,false);
            Verify(p.Names.Count==plans && !p.AR.Active,"plan list unchanged and studio-only run");
            Snap("mini-reset-portrait");
        }
    }
}
