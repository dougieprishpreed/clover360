using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Bindings;
using UObject = UnityEngine.Object;

namespace Unity360.Engine
{
    // Unity 6 engine methods of Object, GameObject, Component, Transform, Behaviour,
    // MonoBehaviour and ScriptableObject. Object arguments are m_CachedPtrs, object
    // results GCHandles (see Bind).
    public static unsafe partial class Icalls
    {
        // ------------------------------------------------------------ Object

        public static void UnityEngine_Object__GetName_Injected(IntPtr self, out ManagedSpanWrapper ret) => Bind.OutStr(Objects.At(self)?.Name ?? "", out ret);
        public static void UnityEngine_Object__SetName_Injected(IntPtr self, ref ManagedSpanWrapper name)
        {
            var o = Objects.At(self);
            if (o == null) return;
            o.Name = Bind.Str(ref name) ?? "";
            // A GameObject and its components share one name.
            var go = o as NGameObject ?? (o as NComponent)?.GameObject;
            if (go != null) { go.Name = o.Name; foreach (var c in go.Components) c.Name = o.Name; }
        }
        public static void UnityEngine_Object__ToString_Injected(IntPtr obj, out ManagedSpanWrapper ret)
        {
            var o = Objects.At(obj);
            Bind.OutStr(o == null ? "null" : o.Name + " (" + o.Managed.GetType().FullName + ")", out ret);
        }
        public static HideFlags UnityEngine_Object__get_hideFlags_Injected(IntPtr self) => Objects.At(self)?.Flags ?? 0;
        public static void UnityEngine_Object__set_hideFlags_Injected(IntPtr self, HideFlags value) { var o = Objects.At(self); if (o != null) o.Flags = value; }
        public static bool UnityEngine_Object__IsPersistent_Injected(IntPtr obj) => Objects.At(obj)?.Persistent ?? false;
        public static void UnityEngine_Object__MarkDirty_Injected(IntPtr self) { }
        public static bool UnityEngine_Object__CurrentThreadIsMainThread() => true;
        public static IntPtr UnityEngine_Object__FindObjectFromInstanceID_Injected(int instanceID) => Objects.Ret(Objects.ByInstanceId(instanceID));
        public static IntPtr UnityEngine_Object__ForceLoadFromInstanceID_Injected(int instanceID) => Objects.Ret(Objects.ByInstanceId(instanceID));
        public static IntPtr UnityEngine_Object__GetPtrFromInstanceID(int instanceID, Type objectType, out bool isMonoBehaviour)
        {
            var o = Objects.ByInstanceId(instanceID);
            isMonoBehaviour = o?.Managed is MonoBehaviour;
            return o == null || o.Destroyed ? IntPtr.Zero : o.Block;
        }

        static readonly string traceDestroy6 = Environment.GetEnvironmentVariable("U360_TRACE_RELEASE");

        public static void UnityEngine_Object__Destroy_Injected(IntPtr obj, float t)
        {
            var o = Objects.At(obj);
            if (o == null) return;
            if (o is NTransform) { Log.Line("Destroying a Transform is not allowed: " + o.Name); return; }
            if (traceDestroy6 != null && o.Name != null && o.Name.Contains(traceDestroy6))
                Log.Line($"TRACE Destroy({o.Name}, {t}) frame {Clock.FrameCount}\n{Environment.StackTrace}");
            PlayerLoop.QueueDestroy(o, t);
        }
        public static void UnityEngine_Object__DestroyImmediate_Injected(IntPtr obj, bool allowDestroyingAssets) => Lifecycle.DestroyNow(Objects.At(obj));
        public static void UnityEngine_Object__DontDestroyOnLoad_Injected(IntPtr target)
        {
            var o = Objects.At(target);
            var go = o as NGameObject ?? (o as NComponent)?.GameObject;
            if (go != null) Scenes.MarkDontDestroy(go);
        }

        public static UObject[] UnityEngine_Object__FindObjectsByType(Type type, FindObjectsInactive findObjectsInactive, FindObjectsSortMode sortMode)
            => Find.ObjectsOfType(type, false, findObjectsInactive == FindObjectsInactive.Include);

        public static IntPtr UnityEngine_Object__Internal_CloneSingle_Injected(IntPtr data)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), null, false, null, null));
        public static IntPtr UnityEngine_Object__Internal_CloneSingleWithParent_Injected(IntPtr data, IntPtr parent, bool worldPositionStays)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), Objects.At(parent) as NTransform, worldPositionStays, null, null));
        public static IntPtr UnityEngine_Object__Internal_InstantiateSingle_Injected(IntPtr data, ref Vector3 pos, ref Quaternion rot)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), null, false, pos, rot));
        public static IntPtr UnityEngine_Object__Internal_InstantiateSingleWithParent_Injected(IntPtr data, IntPtr parent, ref Vector3 pos, ref Quaternion rot)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), Objects.At(parent) as NTransform, false, pos, rot));
        public static IntPtr UnityEngine_Object__Internal_CloneSingleWithParams_Injected(IntPtr data, ref InstantiateParameters parameters)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), Objects.Tr(parameters.parent), parameters.worldSpace, null, null));
        public static IntPtr UnityEngine_Object__Internal_InstantiateSingleWithParams_Injected(IntPtr data, ref Vector3 position, ref Quaternion rotation, ref InstantiateParameters parameters)
            => Objects.Ret(Clone.Instantiate(Bind.Obj<UObject>(data), Objects.Tr(parameters.parent), false, position, rotation));

        // ------------------------------------------------------------ GameObject

        public static void UnityEngine_GameObject__Internal_CreateGameObject_Injected(GameObject self, ref ManagedSpanWrapper name)
        {
            var go = Lifecycle.CreateGameObject(self, Bind.Str(ref name) ?? "New Game Object");
            Scenes.AddRoot(go);
        }
        public static IntPtr UnityEngine_GameObject__CreatePrimitive_Injected(PrimitiveType type)
        {
            var go = Lifecycle.NewManaged<GameObject>();
            UnityEngine_GameObject__Internal_CreateGameObject_Injected(go, ref Unsafe.NullRef<ManagedSpanWrapper>());
            Objects.GO(go).Name = type.ToString();
            Log.Line("CreatePrimitive(" + type + "): an empty object (no primitive meshes yet)");
            return Objects.Ret(go);
        }
        public static IntPtr UnityEngine_GameObject__get_transform_Injected(IntPtr self) => Objects.Ret((Objects.At(self) as NGameObject)?.Transform);
        public static int UnityEngine_GameObject__get_layer_Injected(IntPtr self) => (Objects.At(self) as NGameObject)?.Layer ?? 0;
        public static void UnityEngine_GameObject__set_layer_Injected(IntPtr self, int value) { if (Objects.At(self) is NGameObject g) g.Layer = value; }
        public static void UnityEngine_GameObject__SetActive_Injected(IntPtr self, bool value) { if (Objects.At(self) is NGameObject g) Lifecycle.SetActive(g, value); }
        public static bool UnityEngine_GameObject__get_activeSelf_Injected(IntPtr self) => (Objects.At(self) as NGameObject)?.ActiveSelf ?? false;
        public static bool UnityEngine_GameObject__get_activeInHierarchy_Injected(IntPtr self) => (Objects.At(self) as NGameObject)?.ActiveInHierarchy ?? false;
        public static void UnityEngine_GameObject__get_tag_Injected(IntPtr self, out ManagedSpanWrapper ret) => Bind.OutStr((Objects.At(self) as NGameObject)?.Tag ?? "Untagged", out ret);
        public static void UnityEngine_GameObject__set_tag_Injected(IntPtr self, ref ManagedSpanWrapper value) { if (Objects.At(self) is NGameObject g) g.Tag = Bind.Str(ref value) ?? "Untagged"; }
        public static bool UnityEngine_GameObject__CompareTag_Internal_Injected(IntPtr self, ref ManagedSpanWrapper tag)
            => Objects.At(self) is NGameObject g && Bind.Span(ref tag).SequenceEqual(g.Tag);
        public static IntPtr UnityEngine_GameObject__FindGameObjectWithTag_Injected(ref ManagedSpanWrapper tag)
            => Find.WithTag(Bind.Str(ref tag), true) is var a && a.Length > 0 ? Objects.Ret(a[0]) : IntPtr.Zero;
        public static GameObject[] UnityEngine_GameObject__FindGameObjectsWithTag_Injected(ref ManagedSpanWrapper tag) => Find.WithTag(Bind.Str(ref tag), false);
        public static IntPtr UnityEngine_GameObject__Find_Injected(ref ManagedSpanWrapper name) => Objects.Ret(Find.ByPath(Bind.Str(ref name)));
        public static void UnityEngine_GameObject__get_scene_Injected(IntPtr self, out UnityEngine.SceneManagement.Scene ret)
        {
            ret = default;
            var g = Objects.At(self) as NGameObject;
            ret.m_Handle = g == null ? 0 : g.Scene;
        }
        public static ulong UnityEngine_GameObject__get_sceneCullingMask_Injected(IntPtr self) => ulong.MaxValue;
        public static IntPtr UnityEngine_GameObject__Internal_AddComponentWithType_Injected(IntPtr self, Type componentType)
            => Objects.At(self) is NGameObject g ? Objects.Ret(Lifecycle.AddComponent(g, componentType)) : IntPtr.Zero;
        public static IntPtr UnityEngine_GameObject__AddComponentInternal_Injected(IntPtr self, ref ManagedSpanWrapper className)
            => Objects.At(self) is NGameObject g ? Objects.Ret(Lifecycle.AddComponent(g, Find.TypeByName(Bind.Str(ref className)))) : IntPtr.Zero;

        public static IntPtr UnityEngine_GameObject__GetComponent_Injected(IntPtr self, Type type) => Objects.Ret(Find.Component(Objects.At(self) as NGameObject, type));
        public static IntPtr UnityEngine_GameObject__TryGetComponentInternal_Injected(IntPtr self, Type type) => Objects.Ret(Find.Component(Objects.At(self) as NGameObject, type));
        public static void UnityEngine_GameObject__GetComponentFastPath_Injected(IntPtr self, Type type, IntPtr oneFurtherThanResultValue)
            => WriteResult6(oneFurtherThanResultValue, Find.Component(Objects.At(self) as NGameObject, type));
        public static void UnityEngine_GameObject__TryGetComponentFastPath_Injected(IntPtr self, Type type, IntPtr oneFurtherThanResultValue)
            => WriteResult6(oneFurtherThanResultValue, Find.Component(Objects.At(self) as NGameObject, type));
        public static IntPtr UnityEngine_GameObject__GetComponentByName_Injected(IntPtr self, ref ManagedSpanWrapper type)
            => Objects.Ret(Find.Component(Objects.At(self) as NGameObject, Find.TypeByName(Bind.Str(ref type))));
        public static IntPtr UnityEngine_GameObject__GetComponentInChildren_Injected(IntPtr self, Type type, bool includeInactive)
            => Objects.Ret(Find.InChildren(Objects.At(self) as NGameObject, type, includeInactive));
        public static IntPtr UnityEngine_GameObject__GetComponentInParent_Injected(IntPtr self, Type type, bool includeInactive)
            => Objects.Ret(Find.InParent(Objects.At(self) as NGameObject, type, includeInactive));
        public static Array UnityEngine_GameObject__GetComponentsInternal_Injected(IntPtr self, Type type, bool useSearchTypeAsArrayReturnType,
            bool recursive, bool includeInactive, bool reverse, object resultList)
            => Find.Components(Objects.At(self) as NGameObject, type, useSearchTypeAsArrayReturnType, recursive, includeInactive, reverse, resultList);
        public static int UnityEngine_GameObject__GetComponentCount_Injected(IntPtr self) => (Objects.At(self) as NGameObject)?.Components.Count ?? 0;
        public static IntPtr UnityEngine_GameObject__QueryComponentAtIndex_Injected(IntPtr self, int index)
            => Objects.At(self) is NGameObject g && index >= 0 && index < g.Components.Count ? Objects.Ret(g.Components[index]) : IntPtr.Zero;

        public static void UnityEngine_GameObject__SendMessage_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object value, SendMessageOptions options)
            => Messages.Send(Objects.At(self) as NGameObject, Bind.Str(ref methodName), value, options, 0);
        public static void UnityEngine_GameObject__SendMessageUpwards_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object value, SendMessageOptions options)
            => Messages.Send(Objects.At(self) as NGameObject, Bind.Str(ref methodName), value, options, 1);
        public static void UnityEngine_GameObject__BroadcastMessage_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object parameter, SendMessageOptions options)
            => Messages.Send(Objects.At(self) as NGameObject, Bind.Str(ref methodName), parameter, options, 2);

        /// <summary>
        /// Unity's GetComponent&lt;T&gt; fast path: the result is written into the caller's
        /// CastHelper&lt;T&gt; one pointer before the address it passes.
        /// </summary>
        static void WriteResult6(IntPtr oneFurther, Component c)
        {
            Unsafe.AsRef<object>((void*)(oneFurther - IntPtr.Size)) = c;
        }

        // ------------------------------------------------------------ Component

        public static IntPtr UnityEngine_Component__get_transform_Injected(IntPtr self) => Objects.Ret((Objects.At(self) as NComponent)?.GameObject.Transform);
        public static IntPtr UnityEngine_Component__get_gameObject_Injected(IntPtr self) => Objects.Ret((Objects.At(self) as NComponent)?.GameObject);
        public static void UnityEngine_Component__GetComponentFastPath_Injected(IntPtr self, Type type, IntPtr oneFurtherThanResultValue)
            => WriteResult6(oneFurtherThanResultValue, Find.Component((Objects.At(self) as NComponent)?.GameObject, type));
        public static IntPtr UnityEngine_Component__GetComponent_Injected(IntPtr self, ref ManagedSpanWrapper type)
            => Objects.Ret(Find.Component((Objects.At(self) as NComponent)?.GameObject, Find.TypeByName(Bind.Str(ref type))));
        public static void UnityEngine_Component__GetComponentsForListInternal_Injected(IntPtr self, Type searchType, object resultList)
            => Find.Components((Objects.At(self) as NComponent)?.GameObject, searchType, false, false, true, false, resultList);
        public static void UnityEngine_Component__SendMessage_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object value, SendMessageOptions options)
            => Messages.Send((Objects.At(self) as NComponent)?.GameObject, Bind.Str(ref methodName), value, options, 0);
        public static void UnityEngine_Component__SendMessageUpwards_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object value, SendMessageOptions options)
            => Messages.Send((Objects.At(self) as NComponent)?.GameObject, Bind.Str(ref methodName), value, options, 1);
        public static void UnityEngine_Component__BroadcastMessage_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object parameter, SendMessageOptions options)
            => Messages.Send((Objects.At(self) as NComponent)?.GameObject, Bind.Str(ref methodName), parameter, options, 2);

        // ------------------------------------------------------------ Behaviour / MonoBehaviour

        public static bool UnityEngine_Behaviour__get_enabled_Injected(IntPtr self) => (Objects.At(self) as NComponent)?.Enabled ?? false;
        public static void UnityEngine_Behaviour__set_enabled_Injected(IntPtr self, bool value) => SetEnabled(Objects.At(self) as NComponent, value);
        public static void SetEnabled(NComponent c, bool value)
        {
            if (c is NBehaviour b) Behaviours.SetEnabled(b, value);
            else if (c != null && c.Enabled != value) { c.Enabled = value; Builtins.OnToggled(c, value && c.GameObject.ActiveInHierarchy); }
        }
        public static bool UnityEngine_Behaviour__get_isActiveAndEnabled_Injected(IntPtr self)
        {
            var c = Objects.At(self) as NComponent;
            if (c is NBehaviour b) return b.Awoken && Behaviours.ActiveAndEnabled(b);
            return c != null && c.Enabled && c.GameObject.ActiveInHierarchy;
        }

        public static bool UnityEngine_MonoBehaviour__IsObjectMonoBehaviour_Injected(IntPtr obj) => Objects.At(obj)?.Managed is MonoBehaviour;

        public static Coroutine UnityEngine_MonoBehaviour__StartCoroutineManaged2_Injected(IntPtr self, IEnumerator enumerator)
        {
            var b = Objects.At(self) as NBehaviour;
            if (b == null) return null;
            if (b.Destroyed)
            {
                Log.Line("Coroutine couldn't be started because the behaviour '" + b.Name + "' is destroyed");
                return null;
            }
            if (!b.GameObject.ActiveInHierarchy)
            {
                Log.Line("Coroutine couldn't be started because the game object '" + b.Name + "' is inactive!");
                return null;
            }
            return Coroutines.Start(b, enumerator);
        }
        public static Coroutine UnityEngine_MonoBehaviour__StartCoroutineManaged_Injected(IntPtr self, ref ManagedSpanWrapper methodName, object value)
        {
            var b = Objects.At(self) as NBehaviour;
            if (b == null) return null;
            string name = Bind.Str(ref methodName);
            var m = Behaviours.FindByName(b, name, value == null ? 0 : 1) ?? Behaviours.FindByName(b, name, 1);
            if (m == null) return null;
            var r = Behaviours.Send(b, m, value) as IEnumerator;
            if (r == null) return null;
            var h = UnityEngine_MonoBehaviour__StartCoroutineManaged2_Injected(self, r);
            var st = Coroutines.Of(h);
            if (st != null) st.Name = name;
            return h;
        }
        public static void UnityEngine_MonoBehaviour__StopCoroutineManaged_Injected(IntPtr self, IntPtr routine)
        {
            if (Objects.At(self) is NBehaviour b)
                foreach (var c in b.Coroutines.ToArray()) if (c.Handle != null && c.Handle.m_Ptr == routine) Coroutines.Stop(c);
        }
        public static void UnityEngine_MonoBehaviour__StopCoroutineFromEnumeratorManaged_Injected(IntPtr self, IEnumerator routine)
        {
            if (Objects.At(self) is NBehaviour b)
                foreach (var c in b.Coroutines.ToArray()) if (ReferenceEquals(c.Routine, routine)) Coroutines.Stop(c);
        }
        public static void UnityEngine_MonoBehaviour__StopCoroutine_Injected(IntPtr self, ref ManagedSpanWrapper methodName)
        {
            string name = Bind.Str(ref methodName);
            if (Objects.At(self) is NBehaviour b)
                foreach (var c in b.Coroutines.ToArray()) if (c.Name == name) Coroutines.Stop(c);
        }
        public static void UnityEngine_MonoBehaviour__StopAllCoroutines_Injected(IntPtr self)
        {
            if (Objects.At(self) is NBehaviour b) Coroutines.StopAll(b);
        }
        public static void UnityEngine_MonoBehaviour__InvokeDelayed_Injected(IntPtr self, ref ManagedSpanWrapper methodName, float time, float repeatRate)
        {
            if (Objects.At(self) is NBehaviour b) Behaviours.Invoke(b, Bind.Str(ref methodName), time, repeatRate == 0f ? -1f : repeatRate);
        }
        public static void UnityEngine_MonoBehaviour__CancelInvoke_Injected(IntPtr self, ref ManagedSpanWrapper methodName)
        {
            string name = Bind.Str(ref methodName);
            if (Objects.At(self) is NBehaviour b) foreach (var i in b.Invokes) if (i.Method == name) i.Cancelled = true;
        }
        public static void UnityEngine_MonoBehaviour__Internal_CancelInvokeAll_Injected(IntPtr self)
        {
            if (Objects.At(self) is NBehaviour b) foreach (var i in b.Invokes) i.Cancelled = true;
        }
        public static bool UnityEngine_MonoBehaviour__IsInvoking_Injected(IntPtr self, ref ManagedSpanWrapper methodName)
        {
            string name = Bind.Str(ref methodName);
            return Objects.At(self) is NBehaviour b && b.Invokes.Exists(i => !i.Cancelled && i.Method == name);
        }
        public static bool UnityEngine_MonoBehaviour__Internal_IsInvokingAll_Injected(IntPtr self)
            => Objects.At(self) is NBehaviour b && b.Invokes.Exists(i => !i.Cancelled);
        public static void UnityEngine_MonoBehaviour__GetScriptClassName_Injected(IntPtr self, out ManagedSpanWrapper ret) => Bind.OutStr(Objects.At(self)?.Managed.GetType().Name, out ret);
        public static bool UnityEngine_MonoBehaviour__get_useGUILayout_Injected(IntPtr self) => true;
        public static void UnityEngine_MonoBehaviour__set_useGUILayout_Injected(IntPtr self, bool value) { }
        public static bool UnityEngine_MonoBehaviour__get_didStart_Injected(IntPtr self) => Objects.At(self) is NBehaviour b && b.Started;
        public static bool UnityEngine_MonoBehaviour__get_didAwake_Injected(IntPtr self) => Objects.At(self) is NBehaviour b && b.Awoken;
        public static void UnityEngine_MonoBehaviour__OnCancellationTokenCreated_Injected(IntPtr self) { }

        // ------------------------------------------------------------ ScriptableObject

        public static void UnityEngine_ScriptableObject__CreateScriptableObject(ScriptableObject self) => Scriptables.RegisterScriptable(self);
        public static IntPtr UnityEngine_ScriptableObject__CreateScriptableObjectInstanceFromType_Injected(Type type, bool applyDefaultsAndReset)
            => Objects.Ret(Scriptables.CreateScriptableInstance(type));
        public static IntPtr UnityEngine_ScriptableObject__CreateScriptableObjectInstanceFromName_Injected(ref ManagedSpanWrapper className)
            => Objects.Ret(Scriptables.CreateScriptableInstance(Find.TypeByName(Bind.Str(ref className))));

        // ------------------------------------------------------------ Transform

        static NTransform T6(IntPtr p) => Objects.At(p) as NTransform;

        public static void UnityEngine_Transform__get_position_Injected(IntPtr self, out Vector3 ret) => ret = T6(self)?.Position ?? default;
        public static void UnityEngine_Transform__set_position_Injected(IntPtr self, ref Vector3 value) => SetWorldPosition(T6(self), value);
        public static void SetWorldPosition(NTransform t, Vector3 value)
        {
            if (t == null) return;
            var lp = t.Parent == null ? value : t.Parent.WorldToLocal.MultiplyPoint3x4(value);
            if (lp.Equals(t.LocalPosition)) return;   // the same: nothing below it made new (see set_localPosition)
            t.LocalPosition = lp;
            t.Invalidate();
        }
        public static void UnityEngine_Transform__get_localPosition_Injected(IntPtr self, out Vector3 ret) => ret = T6(self)?.LocalPosition ?? default;
        public static void UnityEngine_Transform__set_localPosition_Injected(IntPtr self, ref Vector3 value)
        {
            var t = T6(self); if (t == null) return;
            // The same value (exactly): nothing to change. Scripts setting a transform to where it is every frame made its
            // whole hierarchy new each frame (world matrices, culling, outlines, UI vertices worked out again: the slot
            // machine's, rp13). The game reads no transform's hasChanged.
            if (value.Equals(t.LocalPosition)) return;
            t.LocalPosition = value; t.Invalidate();
        }
        public static void UnityEngine_Transform__get_rotation_Injected(IntPtr self, out Quaternion ret) => ret = T6(self)?.Rotation ?? Quaternion.identity;
        public static void UnityEngine_Transform__set_rotation_Injected(IntPtr self, ref Quaternion value) => SetWorldRotation(T6(self), value);
        public static void SetWorldRotation(NTransform t, Quaternion value)
        {
            if (t == null) return;
            var lr = t.Parent == null ? value : MathX.Inverse(t.Parent.Rotation) * value;
            if (lr.Equals(t.LocalRotation)) return;
            t.LocalRotation = lr;
            t.Invalidate();
        }
        public static void UnityEngine_Transform__get_localRotation_Injected(IntPtr self, out Quaternion ret) => ret = T6(self)?.LocalRotation ?? Quaternion.identity;
        public static void UnityEngine_Transform__set_localRotation_Injected(IntPtr self, ref Quaternion value)
        {
            var t = T6(self); if (t == null) return;
            if (value.Equals(t.LocalRotation)) return;
            t.LocalRotation = value; t.Invalidate();
        }
        public static void UnityEngine_Transform__get_localScale_Injected(IntPtr self, out Vector3 ret) => ret = T6(self)?.LocalScale ?? Vector3.one;
        public static void UnityEngine_Transform__set_localScale_Injected(IntPtr self, ref Vector3 value)
        {
            var t = T6(self); if (t == null) return;
            if (value.Equals(t.LocalScale)) return;
            t.LocalScale = value; t.Invalidate();
        }
        public static void UnityEngine_Transform__get_lossyScale_Injected(IntPtr self, out Vector3 ret) => ret = T6(self)?.LossyScale ?? Vector3.one;
        public static void UnityEngine_Transform__GetLocalEulerAngles_Injected(IntPtr self, RotationOrder order, out Vector3 ret)
            => ret = MathX.ToEulerRad(T6(self)?.LocalRotation ?? Quaternion.identity) * Mathf.Rad2Deg;
        public static void UnityEngine_Transform__SetLocalEulerAngles_Injected(IntPtr self, ref Vector3 euler, RotationOrder order)
        {
            var t = T6(self); if (t == null) return;
            var lr = MathX.FromEulerRad(euler * Mathf.Deg2Rad);
            if (lr.Equals(t.LocalRotation)) return;
            t.LocalRotation = lr; t.Invalidate();
        }
        public static void UnityEngine_Transform__SetLocalEulerHint_Injected(IntPtr self, ref Vector3 euler) { }
        public static IntPtr UnityEngine_Transform__GetParent_Injected(IntPtr self) => Objects.Ret(T6(self)?.Parent);
        public static void UnityEngine_Transform__SetParent_Injected(IntPtr self, IntPtr parent, bool worldPositionStays)
        {
            var t = T6(self); if (t == null) return;
            Lifecycle.SetParent(t, T6(parent), worldPositionStays);
        }
        public static void UnityEngine_Transform__get_worldToLocalMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = T6(self)?.WorldToLocal ?? Matrix4x4.identity;
        public static void UnityEngine_Transform__get_localToWorldMatrix_Injected(IntPtr self, out Matrix4x4 ret) => ret = T6(self)?.LocalToWorld ?? Matrix4x4.identity;
        public static void UnityEngine_Transform__SetPositionAndRotation_Injected(IntPtr self, ref Vector3 position, ref Quaternion rotation)
        {
            var t = T6(self);
            SetWorldRotation(t, rotation);
            SetWorldPosition(t, position);
        }
        public static void UnityEngine_Transform__SetLocalPositionAndRotation_Injected(IntPtr self, ref Vector3 localPosition, ref Quaternion localRotation)
        {
            var t = T6(self); if (t == null) return;
            if (localPosition.Equals(t.LocalPosition) && localRotation.Equals(t.LocalRotation)) return;
            t.LocalPosition = localPosition; t.LocalRotation = localRotation; t.Invalidate();
        }
        public static void UnityEngine_Transform__GetPositionAndRotation_Injected(IntPtr self, out Vector3 position, out Quaternion rotation)
        {
            var t = T6(self);
            position = t?.Position ?? default; rotation = t?.Rotation ?? Quaternion.identity;
        }
        public static void UnityEngine_Transform__GetLocalPositionAndRotation_Injected(IntPtr self, out Vector3 localPosition, out Quaternion localRotation)
        {
            var t = T6(self);
            localPosition = t?.LocalPosition ?? default; localRotation = t?.LocalRotation ?? Quaternion.identity;
        }
        public static void UnityEngine_Transform__TransformPoint_Injected(IntPtr self, ref Vector3 position, out Vector3 ret)
            => ret = (T6(self)?.LocalToWorld ?? Matrix4x4.identity).MultiplyPoint3x4(position);
        public static void UnityEngine_Transform__InverseTransformPoint_Injected(IntPtr self, ref Vector3 position, out Vector3 ret)
            => ret = (T6(self)?.WorldToLocal ?? Matrix4x4.identity).MultiplyPoint3x4(position);
        public static void UnityEngine_Transform__TransformDirection_Injected(IntPtr self, ref Vector3 direction, out Vector3 ret)
            => ret = (T6(self)?.Rotation ?? Quaternion.identity) * direction;
        public static void UnityEngine_Transform__InverseTransformDirection_Injected(IntPtr self, ref Vector3 direction, out Vector3 ret)
            => ret = MathX.Inverse(T6(self)?.Rotation ?? Quaternion.identity) * direction;
        public static void UnityEngine_Transform__TransformVector_Injected(IntPtr self, ref Vector3 vector, out Vector3 ret)
            => ret = (T6(self)?.LocalToWorld ?? Matrix4x4.identity).MultiplyVector(vector);
        public static void UnityEngine_Transform__InverseTransformVector_Injected(IntPtr self, ref Vector3 vector, out Vector3 ret)
            => ret = (T6(self)?.WorldToLocal ?? Matrix4x4.identity).MultiplyVector(vector);
        public static void UnityEngine_Transform__RotateAroundInternal_Injected(IntPtr self, ref Vector3 axis, float angle)
        {
            var t = T6(self); if (t == null) return;
            SetWorldRotation(t, MathX.AngleAxisRad(angle, axis) * t.Rotation);
        }
        public static void UnityEngine_Transform__Internal_LookAt_Injected(IntPtr self, ref Vector3 worldPosition, ref Vector3 worldUp)
        {
            var t = T6(self); if (t == null) return;
            var d = worldPosition - t.Position;
            if (d.sqrMagnitude < 1e-12f) return;
            SetWorldRotation(t, Quaternion.LookRotation(d, worldUp));
        }
        public static IntPtr UnityEngine_Transform__GetRoot_Injected(IntPtr self)
        {
            var t = T6(self); if (t == null) return IntPtr.Zero;
            while (t.Parent != null) t = t.Parent;
            return Objects.Ret(t);
        }
        public static int UnityEngine_Transform__get_childCount_Injected(IntPtr self) => T6(self)?.Children.Count ?? 0;
        public static IntPtr UnityEngine_Transform__GetChild_Injected(IntPtr self, int index)
        {
            var t = T6(self);
            if (t == null || index < 0 || index >= t.Children.Count) throw new UnityException("Transform child out of bounds");
            return Objects.Ret(t.Children[index]);
        }
        public static void UnityEngine_Transform__DetachChildren_Injected(IntPtr self)
        {
            var t = T6(self); if (t == null) return;
            foreach (var c in t.Children.ToArray()) Lifecycle.SetParent(c, null, true);
        }
        public static void UnityEngine_Transform__SetAsFirstSibling_Injected(IntPtr self) => Sibling6(T6(self), 0);
        public static void UnityEngine_Transform__SetAsLastSibling_Injected(IntPtr self) => Sibling6(T6(self), int.MaxValue);
        public static void UnityEngine_Transform__SetSiblingIndex_Injected(IntPtr self, int index) => Sibling6(T6(self), index);
        static void Sibling6(NTransform t, int index)
        {
            if (t?.Parent == null) return;
            var l = t.Parent.Children;
            l.Remove(t);
            l.Insert(Math.Max(0, Math.Min(index, l.Count)), t);
            NTransform.HierarchyVersion++;
        }
        public static int UnityEngine_Transform__GetSiblingIndex_Injected(IntPtr self)
        {
            var t = T6(self);
            return t?.Parent == null ? 0 : t.Parent.Children.IndexOf(t);
        }
        public static IntPtr UnityEngine_Transform__FindRelativeTransformWithPath_Injected(IntPtr self, ref ManagedSpanWrapper path, bool isActiveOnly)
            => Objects.Ret(Find.ChildByPath(T6(self), Bind.Str(ref path)));
        public static bool UnityEngine_Transform__IsChildOf_Injected(IntPtr self, IntPtr parent)
        {
            var p = T6(parent);
            for (var t = T6(self); t != null; t = t.Parent) if (t == p) return true;
            return false;
        }
        public static bool UnityEngine_Transform__get_hasChanged_Injected(IntPtr self) => T6(self)?.HasChanged ?? false;
        public static void UnityEngine_Transform__set_hasChanged_Injected(IntPtr self, bool value) { var t = T6(self); if (t != null) t.HasChanged = value; }

        // ------------------------------------------------------------ Time (Unity 6 additions)

        public static double UnityEngine_Time__get_timeAsDouble() => UnityEngine_Time__get_time();
        public static double UnityEngine_Time__get_timeSinceLevelLoadAsDouble() => UnityEngine_Time__get_timeSinceLevelLoad();
        public static double UnityEngine_Time__get_fixedTimeAsDouble() => Clock.FixedTime;
        public static double UnityEngine_Time__get_unscaledTimeAsDouble() => Clock.UnscaledTime;
        public static double UnityEngine_Time__get_fixedUnscaledTimeAsDouble() => Clock.FixedUnscaledTime;
        public static double UnityEngine_Time__get_realtimeSinceStartupAsDouble() => Clock.RealtimeSinceStartup;
        public static float UnityEngine_Time__get_maximumParticleDeltaTime() => 0.03f;
        public static void UnityEngine_Time__set_maximumParticleDeltaTime(float value) { }
        public static float UnityEngine_Time__get_captureDeltaTime() => 0f;
        public static void UnityEngine_Time__set_captureDeltaTime(float value) { }
        public static void UnityEngine_Time__get_timeAsRational_Injected(out Unity.IntegerTime.RationalTime ret)
            => ret = new Unity.IntegerTime.RationalTime((long)(UnityEngine_Time__get_time() * 1000000.0), new Unity.IntegerTime.RationalTime.TicksPerSecond(1000000));
    }
}
