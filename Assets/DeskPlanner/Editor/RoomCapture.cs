using System;
using System.IO;
using System.Collections;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Simulation;
using Object=UnityEngine.Object;

namespace DeskPlanner.Editor
{
    // A movement script for the virtual camera. The XR provider owns detection,
    // raycasts and anchor tracking; the demo only calls the normal UI actions.
    public static class RoomCapture
    {
        const string Dir="Builds/Room/";
        const string Key="DeskPlanner.RecordingRoom";
        static Planner p;
        static Camera cam;
        static RenderTexture target;
        static Texture2D frame;
        static int index;
        static Transform sensor;

        // For a laptop without a mouse. This drives only the simulated sensor in
        // Play Mode. Plane selection and placement still run in ArPlacement.
        const string LookCommand="DeskPlanner/Scan floor or view desk _F8";
        static bool moving;
        [MenuItem(LookCommand,true)]
        static bool CanLook()
        {
            if(!EditorApplication.isPlaying || moving || SessionState.GetBool(Key,false))return false;
            var ar=Object.FindAnyObjectByType<ArPlacement>();
            return ar && (ar.State==ArPlacement.Phase.Scanning || ar.State==ArPlacement.Phase.Ready ||
                          ar.State==ArPlacement.Phase.Placed);
        }

        [MenuItem(LookCommand)]
        static void Look()
        {
            if(!CanLook())return;
            var ar=Object.FindAnyObjectByType<ArPlacement>();
            var provider=Object.FindAnyObjectByType<SimulationCameraPoseProvider>();
            if(provider)ar.StartCoroutine(MoveSensor(ar,provider.transform,ar.State==ArPlacement.Phase.Placed));
        }

        static IEnumerator MoveSensor(ArPlacement ar,Transform eye,bool placed)
        {
            moving=true;
            var from=eye.position;
            var rotation=eye.rotation;
            float elapsed=0, duration=placed?1.5f:3.6f;
            try
            {
                while(eye && ar && elapsed<duration)
                {
                    if(placed ? ar.State!=ArPlacement.Phase.Placed :
                       (ar.State!=ArPlacement.Phase.Scanning && ar.State!=ArPlacement.Phase.Ready))yield break;
                    elapsed+=Mathf.Min(.08f,Time.unscaledDeltaTime);
                    float t=Mathf.SmoothStep(0,1,elapsed/duration);
                    float wave=placed?0:Mathf.Sin(t*2*Mathf.PI);
                    var to=placed?new Vector3(.27f,1.48f,-2.56f):new Vector3(0,1.48f,-2.05f);
                    var aim=placed?Quaternion.Euler(16.9f,.5f,0):Quaternion.Euler(35.8f,0,0);
                    eye.SetPositionAndRotation(Vector3.Lerp(from,to,t)+Vector3.right*(.19f*wave),
                        Quaternion.Slerp(rotation,aim,t)*Quaternion.Euler(-5*wave,-10*wave,0));
                    yield return null;
                }
            }
            finally{moving=false;}
        }

        [MenuItem("DeskPlanner/Record XR Simulation")]
        public static void Record()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
               SceneManager.GetActiveScene().isDirty || SceneManager.GetActiveScene().path!=DeskBuild.ScenePath)
                throw new InvalidOperationException("Open the saved DeskPlanner scene first.");
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Dir+"result.txt","PENDING");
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
            if(mode==PlayModeStateChange.EnteredEditMode)moving=false;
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
            File.AppendAllText(Dir+"timeline.tsv",time.ToString("F4",CultureInfo.InvariantCulture)+"\t"+file+"\t"+p.AR.State+"\n");
        }
        static void Position(float x,float pitch,float yaw,float z=-2.05f)
        {
            sensor.SetPositionAndRotation(new Vector3(x,1.48f,z),Quaternion.Euler(pitch,yaw,0));
        }

        static void Report(string info)
        {
            var a=p.AR;
            string result=info+" | "+ARSession.state+" | "+a.State+" | planes "+a.planes.trackables.count+
                " | camera "+a.arCamera.transform.position.ToString("F3")+" "+a.arCamera.transform.eulerAngles.ToString("F1")+
                " | table "+p.Table.position.ToString("F3");
            File.WriteAllText(Dir+"result.txt",result);
            Debug.Log("DeskPlanner XR: "+result);
        }

        static IEnumerator Run()
        {
            yield return null;
            yield return null;
            const string intro="DeskPlanner.IntroSeen";
            int previous=PlayerPrefs.GetInt(intro,-1);
            index=0;
            File.WriteAllText(Dir+"timeline.tsv","");
            target=new RenderTexture(1280,720,24,RenderTextureFormat.ARGB32){antiAliasing=4};
            target.Create();
            frame=new Texture2D(1280,720,TextureFormat.RGB24,false);
            var ui=GameObject.Find("DeskPlanner UI").GetComponent<Canvas>();
            var ar=p.AR;
            try
            {
                if(p.UI.Modal)p.UI.CloseModal();
                p.SetSize(32);p.Shift(-4);p.SetFinish(2);
                p.SetView(2);
                yield return null;
                Vector3 start=p.Items[2].position+Vector3.up*.015f;
                p.PointerDown(ar.studioCamera.WorldToScreenPoint(start));
                p.PointerMove(ar.studioCamera.WorldToScreenPoint(start+Vector3.left*.14f));
                p.PointerUp();p.Select(0);p.SetView(0);
                cam=ar.studioCamera;
                cam.targetTexture=target;
                cam.aspect=16f/9;
                ui.GetComponent<CanvasScaler>().enabled=false;
                ui.renderMode=RenderMode.ScreenSpaceCamera;
                ui.worldCamera=cam;
                ui.planeDistance=.15f;
                ui.scaleFactor=1;
                yield return null;
                foreach(var button in ui.GetComponentsInChildren<Button>())
                {
                    if(button.GetComponentInChildren<Text>()?.text!="В комнату")continue;
                    button.onClick.Invoke();
                    break;
                }
                yield return Snap(136.35,"prompt");
                p.UI.CloseModal();
                cam.targetTexture=null;
                cam=ar.arCamera;
                cam.targetTexture=target;
                cam.aspect=16f/9;
                ui.worldCamera=cam;
                ar.Begin();
                float since=Time.realtimeSinceStartup;
                while(ar.State==ArPlacement.Phase.Starting && Time.realtimeSinceStartup-since<10f)yield return null;
                if(!ar.Active || ar.State==ArPlacement.Phase.Starting){Report("FAIL startup");yield break;}
                yield return null;
                var provider=Object.FindAnyObjectByType<SimulationCameraPoseProvider>();
                if(!provider){Report("FAIL missing pose provider");yield break;}
                sensor=provider.transform;
                Position(0,17,0);
                for(int i=0;i<8;i++)yield return null;
                Report("Scanning");
                yield return Snap(139.4,"scan");
                for(int i=1;i<=88;i++)
                {
                    float t=i/88f;
                    Position(.17f*Mathf.Sin(2*Mathf.PI*t),Mathf.SmoothStep(17,35.8f,t),-9*Mathf.Sin(2*Mathf.PI*t));
                    yield return Snap(139.4+5.9*t);
                }
                for(int i=0;ar.State!=ArPlacement.Phase.Ready && i<320;i++)
                {
                    float a=2*Mathf.PI*i/64;
                    Position(.11f*Mathf.Sin(a),35.8f+3*Mathf.Cos(a),-6*Mathf.Sin(a));
                    yield return null;
                }
                Position(0,35.8f,0);
                for(int i=0;i<10;i++)yield return null;
                yield return Snap(145.5,"outline");
                Report("Placement");
                if(ar.State!=ArPlacement.Phase.Ready){Report("FAIL no surface");yield break;}
                ar.Confirm();
                since=Time.realtimeSinceStartup;
                while(ar.State==ArPlacement.Phase.Starting && Time.realtimeSinceStartup-since<8f)yield return null;
                for(int i=0;i<10;i++)yield return null;
                var anchor=p.Table.GetComponentInParent<ARAnchor>();
                if(!anchor || ar.State!=ArPlacement.Phase.Placed){Report("FAIL anchor");yield break;}
                var anchorId=anchor.trackableId;
                var position=p.Table.position;
                yield return Snap(150,"placed");
                for(int i=1;i<=48;i++)
                {
                    float t=i/48f;
                    Position(Mathf.SmoothStep(0,.27f,t),Mathf.SmoothStep(35.8f,16.9f,t),Mathf.SmoothStep(0,.5f,t),Mathf.SmoothStep(-2.05f,-2.56f,t));
                    yield return Snap(150+3*t);
                }
                yield return Snap(153.2,"anchored");
                for(int i=1;i<=92;i++)
                {
                    float t=i/92f;
                    Position(Mathf.SmoothStep(.27f,-.5f,t),16.9f-.6f*Mathf.Sin(Mathf.PI*t),Mathf.SmoothStep(.5f,18,t),-2.56f+.06f*Mathf.Sin(t*Mathf.PI));
                    yield return Snap(153.3+6.6*t);
                }
                bool valid=ar.State==ArPlacement.Phase.Placed && anchor && anchor.trackingState==TrackingState.Tracking &&
                    anchor==p.Table.GetComponentInParent<ARAnchor>() && ar.anchors.GetAnchor(anchorId)==anchor &&
                    Vector3.Distance(position,p.Table.position)<.01f &&
                    Mathf.Abs(p.Table.position.y-anchor.transform.position.y-.75f)<.002f && p.Validation.ok;
                var description=" | "+anchor?.trackableId+" | localY "+p.Table.localPosition.y+" | drift "+Vector3.Distance(position,p.Table.position);
                Report((valid?"PASS":"FAIL")+description);
                ar.ResetFloor();
                since=Time.realtimeSinceStartup;
                while(ar.anchors.GetAnchor(anchorId) && Time.realtimeSinceStartup-since<4f)yield return null;
                bool reset=!p.Table.gameObject.activeSelf && !p.Table.GetComponentInParent<ARAnchor>() &&
                    !ar.anchors.GetAnchor(anchorId);
                ar.Leave();
                yield return null;
                bool studio=ar.State==ArPlacement.Phase.Studio && ar.studioCamera.isActiveAndEnabled &&
                    (ar.studioCamera.cullingMask & LayerMask.GetMask("XR Simulation"))==0 &&
                    ar.room.activeSelf && p.Table.gameObject.activeSelf && p.Data.size==32 &&
                    Mathf.Abs(p.Validation.gap-2.5f)<.01f;
                File.AppendAllText(Dir+"result.txt","\nRelease anchor: "+(reset?"PASS":"FAIL")+"\nReturn to studio: "+(studio?"PASS":"FAIL")+"\n");
                Debug.Log("DeskPlanner XR: released="+reset+", studio="+studio);
            }
            finally
            {
                if(previous<0)PlayerPrefs.DeleteKey(intro);else PlayerPrefs.SetInt(intro,previous);
                PlayerPrefs.Save();
                if(cam)cam.targetTexture=null;
                target.Release(); Object.Destroy(target); Object.Destroy(frame);
                EditorApplication.isPlaying=false;
            }
        }
    }
}
