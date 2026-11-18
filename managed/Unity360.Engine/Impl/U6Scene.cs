using System;
using UnityEngine;
using UnityEngine.Bindings;
using UnityEngine.SceneManagement;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Unity 6 engine methods of scene loading, AsyncOperation (by its m_Ptr) and JsonUtility.
    public static unsafe partial class Icalls
    {
        static Scenes.Operation Op6(IntPtr p) => Scenes.OpByPtr(p);

        public static IntPtr UnityEngine_SceneManagement_SceneManagerAPIInternal__LoadSceneAsyncNameIndexInternal_Injected(ref ManagedSpanWrapper sceneName, int sceneBuildIndex, ref LoadSceneParameters parameters, bool mustCompleteNextFrame)
        {
            string name = Bind.Str(ref sceneName);
            int index = sceneBuildIndex >= 0 ? sceneBuildIndex : SceneLoader.IndexOf(name);
            var op = SceneLoader.Request(index, parameters.loadSceneMode == LoadSceneMode.Additive, mustCompleteNextFrame);
            return op == null ? IntPtr.Zero : op.m_Ptr;
        }
        public static IntPtr UnityEngine_SceneManagement_SceneManagerAPIInternal__UnloadSceneNameIndexInternal_Injected(ref ManagedSpanWrapper sceneName, int sceneBuildIndex, bool immediately, UnloadSceneOptions options, out bool outSuccess)
        {
            outSuccess = true;
            Log.Line("UnloadScene(" + Bind.Str(ref sceneName) + ", " + sceneBuildIndex + "): additive scenes are not unloaded yet");
            return Scenes.NewOperation(new Scenes.Operation { Done = true, Progress = 1f }).m_Ptr;
        }
        public static int UnityEngine_SceneManagement_SceneManagerAPIInternal__GetNumScenesInBuildSettings() => AssetDb.BuildScenes.Length;
        public static void UnityEngine_SceneManagement_SceneManagerAPIInternal__GetSceneByBuildIndex_Injected(int buildIndex, out Scene ret)
            => L_UnityEngine_SceneManagement_SceneManager__INTERNAL_CALL_GetSceneByBuildIndex(buildIndex, out ret);

        public static bool UnityEngine_AsyncOperation__get_isDone_Injected(IntPtr self) => Op6(self)?.Done ?? true;
        public static float UnityEngine_AsyncOperation__get_progress_Injected(IntPtr self) => Op6(self)?.Progress ?? 1f;
        public static int UnityEngine_AsyncOperation__get_priority_Injected(IntPtr self) => Op6(self)?.Priority ?? 0;
        public static void UnityEngine_AsyncOperation__set_priority_Injected(IntPtr self, int value) { var o = Op6(self); if (o != null) o.Priority = value; }
        public static bool UnityEngine_AsyncOperation__get_allowSceneActivation_Injected(IntPtr self) => Op6(self)?.AllowActivation ?? true;
        public static void UnityEngine_AsyncOperation__set_allowSceneActivation_Injected(IntPtr self, bool value) { var o = Op6(self); if (o != null) o.AllowActivation = value; }
        /// <summary>The managed AsyncOperation of an operation (Unity 6 hands it over): its completed event fires at the end.</summary>
        public static void UnityEngine_AsyncOperation__InternalSetManagedObject(IntPtr ptr, AsyncOperation self)
        {
            var o = Op6(ptr);
            if (o == null) return;
            o.Managed = self;
            if (o.Done) return;
            var prev = o.Complete;
            o.Complete = () =>
            {
                prev?.Invoke();
                try { self.InvokeCompletionEvent(); }
                catch (Exception e) { Exceptions.Report(e, null, "AsyncOperation.completed"); }
            };
        }

        // ------------------------------------------------------------ JsonUtility

        public static void UnityEngine_JsonUtility__ToJsonInternal_Injected(object obj, bool prettyPrint, out ManagedSpanWrapper ret)
            => Bind.OutStr(Json.ToJson(obj, prettyPrint), out ret);
        public static object UnityEngine_JsonUtility__FromJsonInternal_Injected(ref ManagedSpanWrapper json, object objectToOverwrite, Type type)
        {
            string s = Bind.Str(ref json);
            if (objectToOverwrite != null) { Json.Overwrite(s, objectToOverwrite); return objectToOverwrite; }
            return Json.FromJson(s, type);
        }
    }
}
