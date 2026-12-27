using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace DeskPlanner.Editor
{
    // Reproducible, editor-only walkthrough of the same controller and scene as in the APK.
    public static class StudioCapture
    {
        const string Dir="Builds/Demo/";
        const string Key="DeskPlanner.Recording";
        const string Plans="DeskPlanner.v2.plans", Intro="DeskPlanner.IntroSeen";
        static Planner p;
        static Camera cam;
        static RenderTexture target;
        static Texture2D frame;
        static int index;

        [MenuItem("DeskPlanner/Record studio walkthrough")]
        public static void Record()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
               SceneManager.GetActiveScene().isDirty || SceneManager.GetActiveScene().path!=DeskBuild.ScenePath)
                throw new InvalidOperationException("Open the saved DeskPlanner scene first.");
            Directory.CreateDirectory(Dir);
            SessionState.SetBool(Key,true);
            EditorApplication.isPlaying=true;
        }

        [InitializeOnLoadMethod]
        static void Listen()
        {
            EditorApplication.playModeStateChanged-=OnModeChanged;
            EditorApplication.playModeStateChanged+=OnModeChanged;
        }
        static void OnModeChanged(PlayModeStateChange mode)
        {
            if(!SessionState.GetBool(Key,false))return;
            if(mode==PlayModeStateChange.EnteredPlayMode)
            {
                p=Object.FindAnyObjectByType<Planner>();
                if(p)p.StartCoroutine(Run());else EditorApplication.isPlaying=false;
            }
            if(mode==PlayModeStateChange.EnteredEditMode)SessionState.SetBool(Key,false);
        }

        static IEnumerator Snap(double time,string name=null)
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            var old=RenderTexture.active;
            cam.Render();
            RenderTexture.active=target;
            frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            frame.Apply(false);
            RenderTexture.active=old;
            var file=(name??(++index).ToString("D4"))+".png";
            File.WriteAllBytes(Dir+file,frame.EncodeToPNG());
            if(time>=0)
                File.AppendAllText(Dir+"timeline.tsv",time.ToString("F4",CultureInfo.InvariantCulture)+"\t"+file+"\n");
        }
        static IEnumerator Orbit(double start,double end, float a,float b,float e1,float e2)
        {
            int steps=(int)((end-start)*20);
            for(int i=1;i<=steps;i++)
            {
                float t=(float)i/steps;
                p.Orbit(Mathf.SmoothStep(a,b,t),Mathf.SmoothStep(e1,e2,t));
                p.UI.Refresh();
                yield return Snap(start+(end-start)*t);
            }
        }
        static IEnumerator Drag(int item,Vector3 diff,double start,double end)
        {
            var a=p.Items[item].position+Vector3.up*.015f;
            Vector2 s=cam.WorldToScreenPoint(a);
            p.PointerDown(s);
            Debug.Log("DeskPlanner: drag "+item+", selected "+p.Selected);
            for(int i=0;i<=36;i++)
            {
                float t=i/36f;
                s=cam.WorldToScreenPoint(a+diff*Mathf.SmoothStep(0,1,t));
                p.PointerMove(s);
                double time=start+(end-start)*t;
                File.AppendAllText(Dir+"pointer.tsv",string.Format(CultureInfo.InvariantCulture,"{0:F4}\t{1:F2}\t{2:F2}\n",time,s.x,720-s.y));
                yield return Snap(time);
            }
            p.PointerUp();
            yield return Snap(end+.3);
        }

        static IEnumerator Run()
        {
            yield return null;
            yield return null;
            // Do not touch personal plans. Abort instead of overwriting an existing library.
            if(PlayerPrefs.HasKey(Plans))
            {
                Debug.LogWarning("DeskPlanner: record in an empty editor profile to protect saved layouts.");
                EditorApplication.isPlaying=false;
                yield break;
            }
            var intro=PlayerPrefs.GetInt(Intro,-1);
            index=0;
            File.WriteAllText(Dir+"timeline.tsv","");
            File.WriteAllText(Dir+"pointer.tsv","");
            cam=p.AR.studioCamera;
            target=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32){antiAliasing=4};
            target.Create();
            frame=new Texture2D(1280,720,TextureFormat.RGB24,false);
            var ui=GameObject.Find("DeskPlanner UI").GetComponent<Canvas>();
            cam.targetTexture=target;
            cam.aspect=16f/9;
            ui.GetComponent<CanvasScaler>().enabled=false;
            ui.renderMode=RenderMode.ScreenSpaceCamera;
            ui.worldCamera=cam;
            ui.planeDistance=.15f;
            ui.scaleFactor=1;
            const string plan="Домашний стол";
            bool saved=false;
            try
            {
                if(!p.UI.Modal)p.UI.ShowHelp();
                yield return Snap(8,"help");
                p.UI.CloseModal();
                yield return Snap(15.6,"front");
                yield return Orbit(17,19,-13,15,23,26);
                yield return Orbit(20,22.5,15,-13,26,23);
                p.SetView(0);yield return Snap(22.7);
                p.Select(1);yield return Snap(24.6,"pc");
                p.Select(0);yield return Snap(32.4);
                p.SetSize(27);yield return Snap(40.35,"medium");
                p.SetSize(32);yield return Snap(48.4,"conflict");
                Debug.Log("DeskPlanner: overlap "+p.Validation.message);
                p.Shift(-4);yield return Snap(60.2,"fixed");
                Debug.Log("DeskPlanner: adjusted "+p.Validation.message);
                p.SetView(1);yield return Snap(66.9,"side");
                p.SetView(2);yield return Snap(72.35);
                p.ToggleContours();yield return Snap(73.9);
                p.Select(3);yield return Snap(75.5,"top");
                yield return Drag(2,Vector3.left*.14f,81.4,84);
                p.Turn(5);yield return Snap(88.8,"turn");
                p.Turn(-5);yield return Snap(93.7);
                yield return Drag(3,Vector3.back*.21f,97.1,99.5);
                yield return new WaitForSecondsRealtime(2.7f);
                yield return Snap(102.5);
                p.ToggleContours();yield return Snap(103.15);
                p.SetView(0);yield return Snap(104.15);
                p.Select(4);yield return Snap(105.4);
                p.SetFinish(1);yield return Snap(106.5);
                p.SetFinish(2);yield return Snap(109.65,"ice");
                p.UI.ShowSave();yield return Snap(112.2);
                for(int i=1;i<=plan.Length;i++)
                {
                    p.UI.SetSaveName(plan.Substring(0,i));yield return Snap(114+2.0*i/plan.Length);
                }
                saved=p.Save(plan); p.UI.CloseModal();
                yield return Snap(117.1,"saved");
                yield return new WaitForSecondsRealtime(2.7f);
                yield return Snap(119.8);
                p.UI.ShowReset();yield return Snap(120.9);
                p.UI.CloseModal();p.ResetPlan();yield return Snap(123.25);
                p.UI.ShowLoad();yield return Snap(128.35,"library");
                p.UI.CloseModal();p.Load(plan);yield return Snap(131.1,"loaded");
                yield return new WaitForSecondsRealtime(2.7f);
                yield return Snap(133.8);
                yield return Orbit(134.7,138.5,-13,-45,23,31);
                yield return Orbit(139,143,-45,-13,31,23);
                ui.enabled=false;
                yield return Snap(-1,"cover");
                bool valid=saved && p.Data.size==32 && p.Data.finish==2 && p.Validation.ok &&
                    Mathf.Abs(p.Validation.gap-2.5f)<.01f && p.Data.items[2].x<-.2f &&
                    Mathf.Abs(p.Data.items[3].z+.16f)<.001f;
                var result=(valid?"PASS":"FAIL")+" "+JsonUtility.ToJson(p.Data);
                File.WriteAllText(Dir+"result.txt",result);
                Debug.Log("DeskPlanner: walkthrough "+result);
            }
            finally
            {
                if(saved)PlayerPrefs.DeleteKey(Plans);
                if(intro<0)PlayerPrefs.DeleteKey(Intro);else PlayerPrefs.SetInt(Intro,intro);
                PlayerPrefs.Save();
                cam.targetTexture=null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(frame);
                EditorApplication.isPlaying=false;
            }
        }
    }
}
