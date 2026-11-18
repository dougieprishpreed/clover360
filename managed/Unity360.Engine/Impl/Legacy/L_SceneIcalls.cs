using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static string L_UnityEngine_SceneManagement_Scene__GetPathInternal(int sceneHandle) => SceneOf(sceneHandle)?.Path ?? "";

        public static string L_UnityEngine_SceneManagement_Scene__GetNameInternal(int sceneHandle) => SceneOf(sceneHandle)?.Name ?? "";

        public static void L_UnityEngine_SceneManagement_Scene__SetNameInternal(int sceneHandle, string name) { var s = SceneOf(sceneHandle); if (s != null) s.Name = name; }

        public static string L_UnityEngine_SceneManagement_Scene__GetGUIDInternal(int sceneHandle) => "";

        public static int L_UnityEngine_SceneManagement_SceneManager__get_sceneCountInBuildSettings() => AssetDb.BuildScenes.Length;

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetActiveScene(out Scene value) => value = new Scene { m_Handle = Scenes.ActiveHandle };

        public static bool L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_SetActiveScene(ref Scene scene)
        {
            var s = SceneOf(scene.m_Handle);
            if (s == null || !s.Loaded) return false;
            var old = new Scene { m_Handle = Scenes.ActiveHandle };
            Scenes.ActiveHandle = s.Handle;
            return true;
        }

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetSceneByPath(string scenePath, out Scene value)
            => value = new Scene { m_Handle = Scenes.All.FirstOrDefault(s => s.Loaded && string.Equals(s.Path, scenePath, StringComparison.OrdinalIgnoreCase))?.Handle ?? 0 };

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetSceneByName(string name, out Scene value)
            => value = new Scene { m_Handle = Scenes.All.FirstOrDefault(s => s.Loaded && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))?.Handle ?? 0 };

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetSceneByBuildIndex(int buildIndex, out Scene value)
            => value = new Scene { m_Handle = Scenes.All.FirstOrDefault(s => s.Loaded && s.BuildIndex == buildIndex)?.Handle ?? 0 };

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetSceneAt(int index, out Scene value)
        {
            var loaded = Scenes.All.Where(s => s.Loaded).ToList();
            value = new Scene { m_Handle = index >= 0 && index < loaded.Count ? loaded[index].Handle : 0 };
        }

        public static AsyncOperation L_UnityEngine_SceneManagement_SceneManager__LoadSceneAsyncNameIndexInternal(string sceneName, int sceneBuildIndex, bool isAdditive, bool mustCompleteNextFrame)
        {
            int index = sceneBuildIndex >= 0 ? sceneBuildIndex : SceneLoader.IndexOf(sceneName);
            return SceneLoader.Request(index, isAdditive, mustCompleteNextFrame);
        }

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_CreateScene(string sceneName, out Scene value)
            => value = new Scene { m_Handle = Scenes.Create(sceneName, -1).Handle };

        public static void L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_MoveGameObjectToScene(GameObject go, ref Scene scene)
        {
            var g = Engine.Objects.GO(go);
            if (g == null || g.Transform.Parent != null) return;
            Scenes.RemoveRoot(g);
            g.Scene = scene.m_Handle; g.DontDestroy = false;
            Scenes.AddRoot(g);
        }

        public static bool L_UnityEngine_AsyncOperation__get_isDone(AsyncOperation self) => Scenes.IsDone(self);

        public static float L_UnityEngine_AsyncOperation__get_progress(AsyncOperation self) => Scenes.Op(self)?.Progress ?? 1f;

        public static int L_UnityEngine_AsyncOperation__get_priority(AsyncOperation self) => Scenes.Op(self)?.Priority ?? 0;

        public static void L_UnityEngine_AsyncOperation__set_priority(AsyncOperation self, int value) { var o = Scenes.Op(self); if (o != null) o.Priority = value; }

        public static bool L_UnityEngine_AsyncOperation__get_allowSceneActivation(AsyncOperation self) => Scenes.Op(self)?.AllowActivation ?? true;

        public static void L_UnityEngine_AsyncOperation__set_allowSceneActivation(AsyncOperation self, bool value) { var o = Scenes.Op(self); if (o != null) o.AllowActivation = value; }

        public static UObject L_UnityEngine_Resources__Load(string path, Type systemTypeInstance)
        {
            if (path == null) return null;
            string key = path.Replace('\\', '/').ToLowerInvariant();
            var ggm = AssetDb.File("globalgamemanagers");
            foreach (var kv in AssetDb.ResourceList)
            {
                if (!string.Equals(kv.Key, key, StringComparison.Ordinal)) continue;
                var o = AsType(AssetDb.Resolve(ggm, kv.Value), systemTypeInstance);
                if (o != null) return o;
            }
            return null;
        }

        public static UObject[] L_UnityEngine_Resources__LoadAll(string path, Type systemTypeInstance)
        {
            string key = (path ?? "").Replace('\\', '/').ToLowerInvariant().TrimEnd('/');
            var ggm = AssetDb.File("globalgamemanagers");
            var r = new List<UObject>();
            foreach (var kv in AssetDb.ResourceList)
            {
                if (!(key.Length == 0 || kv.Key == key || kv.Key.StartsWith(key + "/", StringComparison.Ordinal))) continue;
                var o = AsType(AssetDb.Resolve(ggm, kv.Value), systemTypeInstance);
                if (o != null) r.Add(o);
            }
            var arr = (UObject[])Array.CreateInstance(systemTypeInstance ?? typeof(UObject), r.Count);
            for (int i = 0; i < r.Count; i++) arr[i] = r[i];
            return arr;
        }

        public static ResourceRequest L_UnityEngine_Resources__LoadAsyncInternal(string path, Type type)
        {
            // ResourceRequest.asset is Resources.Load(m_Path, m_Type); the load itself is synchronous.
            var req = new ResourceRequest { m_Path = path, m_Type = type };
            var op = Scenes.NewOperation(new Scenes.Operation { Done = true, Progress = 1 });
            req.m_Ptr = op.m_Ptr;
            return req;
        }

        public static UObject[] L_UnityEngine_Resources__FindObjectsOfTypeAll(Type type) => Find.ObjectsOfType(type, true);

        public static void L_UnityEngine_Resources__UnloadAsset(UObject assetToUnload) { }

        public static AsyncOperation L_UnityEngine_Resources__UnloadUnusedAssets()
        {
            AssetUnload.Requested();
            return Scenes.NewOperation(new Scenes.Operation { Done = true, Progress = 1 });
        }

    }
}
