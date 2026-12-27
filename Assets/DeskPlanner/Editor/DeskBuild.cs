using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using Unity.XR.CoreUtils;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARCore;

namespace DeskPlanner.Editor
{
    public static class DeskBuild
    {
        public const string ScenePath = "Assets/DeskPlanner/Scenes/DeskPlanner.unity";
        const string Models = "Assets/DeskPlanner/Preview";


        [InitializeOnLoadMethod]
        static void FirstOpen()
        {
            EditorApplication.delayCall+=()=>{
                if(EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
                   EditorApplication.isCompiling || Application.isBatchMode || File.Exists(ScenePath)) return;
                if(SceneManager.GetActiveScene().isDirty)return;
                Generate();
            };
        }

        static GameObject Node(string name,Transform parent=null)
        {
            var obj=new GameObject(name);
            if(parent) obj.transform.SetParent(parent,false);
            return obj;
        }
        static Camera CameraNode(string name,Transform parent)
        {
            var go=Node(name,parent);
            go.tag="MainCamera";
            var cam=go.AddComponent<Camera>();
            cam.nearClipPlane=.035f;
            cam.farClipPlane=30;
            cam.fieldOfView=42;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.91f,.92f,.89f);
            go.AddComponent<AudioListener>();
            return cam;
        }
        static void Box(Transform root,Vector3 size,float height)
        {
            root.gameObject.layer=8;
            var col=root.gameObject.AddComponent<BoxCollider>();
            col.center=new Vector3(0,height,0);
            col.size=size;
        }
        [MenuItem("DeskPlanner/Open studio")]
        public static void Open()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            if(File.Exists(ScenePath))EditorSceneManager.OpenScene(ScenePath);else Generate();
        }
        [MenuItem("DeskPlanner/Create initial scene")]
        public static void Generate()
        {
            if(File.Exists(ScenePath)){Debug.Log("DeskPlanner: the existing scene has been preserved.");return;}
            if(SceneManager.GetActiveScene().isDirty)throw new InvalidOperationException("Save the current scene first.");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var app=Node("DeskPlanner").AddComponent<Planner>();
            app.AR=app.gameObject.AddComponent<ArPlacement>();
            app.UI=app.gameObject.AddComponent<PlannerUI>();
            var ar=app.AR;
            var studio=Node("Studio");
            ar.room=Node("Room • preview only",studio.transform);
            ar.studioCamera=CameraNode("Studio Camera",studio.transform);
            var rot=Quaternion.Euler(23f,13f,0);
            var centre=new Vector3(0,-.085f,0)+rot*Vector3.right*.307f;
            ar.studioCamera.transform.SetPositionAndRotation(centre-rot*Vector3.forward*2.41f,rot);
            var sessionObject=Node("AR Session");
            sessionObject.SetActive(false);
            ar.session=sessionObject.AddComponent<ARSession>();
            ar.session.attemptUpdate=true;
            sessionObject.AddComponent<ARInputManager>();
            var rig=Node("XR Origin (AR)");
            rig.SetActive(false);
            var offset=Node("Camera Offset",rig.transform);
            var camera=ar.arCamera=CameraNode("AR Camera",offset.transform);
            var cameraGo=camera.gameObject;
            camera.backgroundColor=Color.black;
            cameraGo.AddComponent<ARCameraManager>();
            cameraGo.AddComponent<ARCameraBackground>();
            var pose=cameraGo.AddComponent<TrackedPoseDriver>();
            var position=new InputAction("Device position",InputActionType.Value,"<HandheldARInputDevice>/devicePosition",expectedControlType:"Vector3");
            position.AddBinding("<XRHMD>/centerEyePosition");
            var rotation=new InputAction("Device rotation",InputActionType.Value,"<HandheldARInputDevice>/deviceRotation",expectedControlType:"Quaternion");
            rotation.AddBinding("<XRHMD>/centerEyeRotation");
            pose.positionInput=new InputActionProperty(position);
            pose.rotationInput=new InputActionProperty(rotation);
            pose.ignoreTrackingState=true;
            var origin=rig.AddComponent<XROrigin>();
            origin.Origin=rig; origin.Camera=camera;origin.CameraFloorOffsetObject=offset;
            origin.RequestedTrackingOriginMode=XROrigin.TrackingOriginMode.Device;
            origin.CameraYOffset=0;
            ar.planes=rig.AddComponent<ARPlaneManager>();
            ar.planes.requestedDetectionMode=PlaneDetectionMode.Horizontal;
            ar.raycaster=rig.AddComponent<ARRaycastManager>();
            ar.anchors=rig.AddComponent<ARAnchorManager>();
            app.Table=ar.tabletop=Node("Workstation • 120 x 60 cm",app.transform).transform;
            app.Desk=Node("Desk",app.Table).transform;
            var initial=Layout.NewPlan();
            app.Items=new Transform[4];
            var names=new[]{"Monitor","Computer","Keyboard","Mouse"};
            for(int i=0;i<4;i++)
            {
                app.Items[i]=Node(names[i],app.Table).transform;
                var p=initial.items[i];
                app.Items[i].localPosition=new Vector3(p.x,0,p.z);
            }
            Box(app.Desk,new Vector3(1.2f,.034f,.6f),-.017f);
            Box(app.Items[0],new Vector3(.24f,.018f,.18f),.009f);
            Box(app.Items[0],new Vector3(.04f,.087f,.04f),.0615f);
            Box(app.Items[0],new Vector3(.55f,.309375f,.036f),.2596875f);
            Box(app.Items[1],new Vector3(initial.CaseMm(0),initial.CaseMm(2),initial.CaseMm(1))*.001f,
                initial.CaseMm(2)*.0005f);
            Box(app.Items[2],new Vector3(.44f,.032f,.15f),.016f);
            Box(app.Items[3],new Vector3(.068f,.04f,.115f),.02f);
            // Persist a scene preview with named submeshes. Runtime geometry uses the same generator.
            Furniture.Build(app.Desk,app.Items,ar.room.transform,24,0,initial.pcModel,initial.pcOpen);
            if(!AssetDatabase.IsValidFolder(Models))AssetDatabase.CreateFolder("Assets/DeskPlanner","Preview");
            int id=0;
            foreach(var root in new[]{app.Table,ar.room.transform})
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer=filter.GetComponent<MeshRenderer>();
                var baseName=Models+"/"+(++id).ToString("00")+"-"+filter.name.Replace("/","-");
                filter.gameObject.tag="EditorOnly";
                AssetDatabase.CreateAsset(filter.sharedMesh,AssetDatabase.GenerateUniqueAssetPath(baseName+".asset"));
                AssetDatabase.CreateAsset(renderer.sharedMaterial,AssetDatabase.GenerateUniqueAssetPath(baseName+".mat"));
            }
            if(!EditorSceneManager.SaveScene(scene,ScenePath))throw new IOException(ScenePath);
            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
            AssetDatabase.SaveAssets();
            if(SceneView.lastActiveSceneView)
                SceneView.lastActiveSceneView.LookAt(new Vector3(0,-.08f,0),rot,1.08f,false,true);
            Debug.Log("DeskPlanner: scene created, preview objects = "+id+", GUID = "+AssetDatabase.AssetPathToGUID(ScenePath));
        }

        // The entire Canvas is created at runtime. The scene dependency walk
        // cannot see the materials used by Graphic, Text and InputField.
        [MenuItem("DeskPlanner/Prepare Android UI")]
        public static void PrepareAndroidUI()
        {
            var settings=new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var includes=settings.FindProperty("m_AlwaysIncludedShaders");
            if(includes==null)throw new BuildFailedException("Missing Always Included Shaders setting.");
            void Keep(Shader shader)
            {
                if(!shader)throw new BuildFailedException("Required Canvas shader not found.");
                for(int i=0;i<includes.arraySize;i++)
                    if(includes.GetArrayElementAtIndex(i).objectReferenceValue==shader)return;
                int index=includes.arraySize++;
                includes.GetArrayElementAtIndex(index).objectReferenceValue=shader;
            }
            var graphics=UnityEngine.UI.Graphic.defaultGraphicMaterial.shader;
            Keep(Shader.Find("UI/Default"));
            Keep(Shader.Find("UI/Default Font"));
            Keep(Shader.Find("UI/DefaultETC1"));
            Keep(graphics);
            settings.ApplyModifiedPropertiesWithoutUndo();
            PlayerSettings.bundleVersion="2.4.0";
            PlayerSettings.Android.bundleVersionCode=10;
            PlayerSettings.allowedAutorotateToPortrait=true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown=true;
            PlayerSettings.allowedAutorotateToLandscapeLeft=true;
            PlayerSettings.allowedAutorotateToLandscapeRight=true;
            PlayerSettings.Android.autoRotationBehavior=AndroidAutoRotationBehavior.Sensor;
            PlayerSettings.defaultInterfaceOrientation=UIOrientation.AutoRotation;
            AssetDatabase.SaveAssets();
            Debug.Log($"DeskPlanner: Android UI ready. Canvas={graphics.name}, included={includes.arraySize}");
        }

        [MenuItem("DeskPlanner/Build Android APK")]
        public static void Android() => BuildApk(BuildOptions.None);

        [MenuItem("DeskPlanner/Build and run on Android")]
        public static void AndroidRun() => BuildApk(BuildOptions.AutoRunPlayer);

        static void BuildApk(BuildOptions options)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)
                throw new BuildFailedException("Stop Play Mode before building.");
            if(!File.Exists(ScenePath))Generate();
            if(EditorUserBuildSettings.activeBuildTarget!=BuildTarget.Android &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android,BuildTarget.Android))
                throw new BuildFailedException("Install Android Build Support with Android SDK, NDK and OpenJDK.");
            var config=XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            if(!config || !config.Manager || !config.Manager.activeLoaders.AnyLoader())
                throw new BuildFailedException("Enable Google ARCore in XR Plug-in Management > Android.");
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,"ru.deskplanner.unity");
            PrepareAndroidUI();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android,ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures=AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion=AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion=AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});
            EditorUserBuildSettings.buildAppBundle=false;

            EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};
            Directory.CreateDirectory("Builds");
            AssetDatabase.SaveAssets();
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{ScenePath},locationPathName="Builds/DeskPlanner-Unity.apk",
                target=BuildTarget.Android,options=options});
            if(report.summary.result!=BuildResult.Succeeded)
                throw new BuildFailedException("DeskPlanner APK build failed: "+report.summary.result);
            Debug.Log("DeskPlanner: Android APK built, bytes = "+report.summary.totalSize);
        }

        static bool AnyLoader(this System.Collections.Generic.IReadOnlyList<UnityEngine.XR.Management.XRLoader> loaders)
        {
            foreach(var loader in loaders)if(loader is ARCoreLoader)return true;
            return false;
        }
    }
}
