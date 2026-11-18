using System;
using System.Collections.Generic;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_Raycast(ref Vector2 origin, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, out RaycastHit2D raycastHit)
            => raycastHit = First(Physics.Cast(origin, Physics.PointShape, direction, distance, contactFilter));

        public static RaycastHit2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_RaycastAll(ref Vector2 origin, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter)
            => Physics.Cast(origin, Physics.PointShape, direction, distance, contactFilter).Hits();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_RaycastNonAlloc(ref Vector2 origin, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
            => Fill(Physics.Cast(origin, Physics.PointShape, direction, distance, contactFilter), results);

        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_Linecast(ref Vector2 start, ref Vector2 end, ref ContactFilter2D contactFilter, out RaycastHit2D raycastHit)
            => raycastHit = First(Physics.Cast(start, Physics.PointShape, end - start, (end - start).magnitude, contactFilter));

        public static RaycastHit2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_LinecastAll(ref Vector2 start, ref Vector2 end, ref ContactFilter2D contactFilter)
            => Physics.Cast(start, Physics.PointShape, end - start, (end - start).magnitude, contactFilter).Hits();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_LinecastNonAlloc(ref Vector2 start, ref Vector2 end, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
            => Fill(Physics.Cast(start, Physics.PointShape, end - start, (end - start).magnitude, contactFilter), results);

        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CircleCast(ref Vector2 origin, float radius, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, out RaycastHit2D raycastHit)
            => raycastHit = First(Physics.Cast(origin, Physics.CircleShape(Vector2.zero, radius), direction, distance, contactFilter));

        public static RaycastHit2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CircleCastAll(ref Vector2 origin, float radius, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter)
            => Physics.Cast(origin, Physics.CircleShape(Vector2.zero, radius), direction, distance, contactFilter).Hits();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CircleCastNonAlloc(ref Vector2 origin, float radius, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
            => Fill(Physics.Cast(origin, Physics.CircleShape(Vector2.zero, radius), direction, distance, contactFilter), results);

        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_BoxCast(ref Vector2 origin, ref Vector2 size, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, out RaycastHit2D raycastHit)
            => raycastHit = First(Physics.Cast(origin, Physics.BoxShape(size, angle), direction, distance, contactFilter));

        public static RaycastHit2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_BoxCastAll(ref Vector2 origin, ref Vector2 size, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter)
            => Physics.Cast(origin, Physics.BoxShape(size, angle), direction, distance, contactFilter).Hits();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_BoxCastNonAlloc(ref Vector2 origin, ref Vector2 size, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
            => Fill(Physics.Cast(origin, Physics.BoxShape(size, angle), direction, distance, contactFilter), results);

        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CapsuleCast(ref Vector2 origin, ref Vector2 size, CapsuleDirection2D capsuleDirection, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, out RaycastHit2D raycastHit)
            => raycastHit = First(Physics.Cast(origin, Physics.CapsuleShape(size, capsuleDirection, angle), direction, distance, contactFilter));

        public static RaycastHit2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CapsuleCastAll(ref Vector2 origin, ref Vector2 size, CapsuleDirection2D capsuleDirection, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter)
            => Physics.Cast(origin, Physics.CapsuleShape(size, capsuleDirection, angle), direction, distance, contactFilter).Hits();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_CapsuleCastNonAlloc(ref Vector2 origin, ref Vector2 size, CapsuleDirection2D capsuleDirection, float angle, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
            => Fill(Physics.Cast(origin, Physics.CapsuleShape(size, capsuleDirection, angle), direction, distance, contactFilter), results);

        public static void L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_GetRayIntersection(ref Ray ray, float distance, int layerMask, out RaycastHit2D raycastHit)
        {
            var f = new ContactFilter2D { useTriggers = Physics.QueriesHitTriggers, useLayerMask = true, layerMask = layerMask };
            raycastHit = First(Physics.Cast(new Vector2(ray.origin.x, ray.origin.y), Physics.PointShape, Vector2.zero, 0, f));
        }

        public static Collider2D L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapPoint(ref Vector2 point, ref ContactFilter2D contactFilter)
        { var l = Physics.OverlapShape(Physics.CircleShape(point, 0), contactFilter); return l.Count > 0 ? (Collider2D)l[0].Managed : null; }

        public static Collider2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapPointAll(ref Vector2 point, ref ContactFilter2D contactFilter)
            => Physics.OverlapShape(Physics.CircleShape(point, 0), contactFilter).Colliders();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapPointNonAlloc(ref Vector2 point, ref ContactFilter2D contactFilter, Collider2D[] results)
            => Fill(Physics.OverlapShape(Physics.CircleShape(point, 0), contactFilter), results);

        public static Collider2D L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapCircle(ref Vector2 point, float radius, ref ContactFilter2D contactFilter)
        { var l = Physics.OverlapShape(Physics.CircleShape(point, radius), contactFilter); return l.Count > 0 ? (Collider2D)l[0].Managed : null; }

        public static Collider2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapCircleAll(ref Vector2 point, float radius, ref ContactFilter2D contactFilter)
            => Physics.OverlapShape(Physics.CircleShape(point, radius), contactFilter).Colliders();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapCircleNonAlloc(ref Vector2 point, float radius, ref ContactFilter2D contactFilter, Collider2D[] results)
            => Fill(Physics.OverlapShape(Physics.CircleShape(point, radius), contactFilter), results);

        public static Collider2D L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapBox(ref Vector2 point, ref Vector2 size, float angle, ref ContactFilter2D contactFilter)
        { var l = Physics.OverlapShape(Physics.Moved(Physics.BoxShape(size, angle), point), contactFilter); return l.Count > 0 ? (Collider2D)l[0].Managed : null; }

        public static Collider2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapBoxAll(ref Vector2 point, ref Vector2 size, float angle, ref ContactFilter2D contactFilter)
            => Physics.OverlapShape(Physics.Moved(Physics.BoxShape(size, angle), point), contactFilter).Colliders();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapBoxNonAlloc(ref Vector2 point, ref Vector2 size, float angle, ref ContactFilter2D contactFilter, Collider2D[] results)
            => Fill(Physics.OverlapShape(Physics.Moved(Physics.BoxShape(size, angle), point), contactFilter), results);

        public static Collider2D L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapArea(ref Vector2 pointA, ref Vector2 pointB, ref ContactFilter2D contactFilter)
        { var l = Physics.OverlapShape(Area(pointA, pointB), contactFilter); return l.Count > 0 ? (Collider2D)l[0].Managed : null; }

        public static Collider2D[] L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapAreaAll(ref Vector2 pointA, ref Vector2 pointB, ref ContactFilter2D contactFilter)
            => Physics.OverlapShape(Area(pointA, pointB), contactFilter).Colliders();

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapAreaNonAlloc(ref Vector2 pointA, ref Vector2 pointB, ref ContactFilter2D contactFilter, Collider2D[] results)
            => Fill(Physics.OverlapShape(Area(pointA, pointB), contactFilter), results);

        public static Collider2D L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapCapsule(ref Vector2 point, ref Vector2 size, CapsuleDirection2D direction, float angle, ref ContactFilter2D contactFilter)
        { var l = Physics.OverlapShape(Physics.Moved(Physics.CapsuleShape(size, direction, angle), point), contactFilter); return l.Count > 0 ? (Collider2D)l[0].Managed : null; }

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_Internal_OverlapCapsuleNonAlloc(ref Vector2 point, ref Vector2 size, CapsuleDirection2D direction, float angle, ref ContactFilter2D contactFilter, Collider2D[] results)
            => Fill(Physics.OverlapShape(Physics.Moved(Physics.CapsuleShape(size, direction, angle), point), contactFilter), results);

        public static int L_UnityEngine_Physics2D__INTERNAL_CALL_OverlapCollider(Collider2D collider, ref ContactFilter2D contactFilter, Collider2D[] results)
        {
            var c = Col(collider);
            if (c == null) return 0;
            var found = new List<NCollider2D>();
            foreach (var s in c.Shapes())
                foreach (var o in Physics.OverlapShape(s, contactFilter))
                    if (o != c && !found.Contains(o)) found.Add(o);
            return Fill(found, results);
        }

        public static int L_UnityEngine_LayerMask__NameToLayer(string layerName)
        {
            for (int i = 0; i < 32; i++) if (AssetDb.Layers[i] == layerName) return i;
            return -1;
        }

        public static string L_UnityEngine_LayerMask__LayerToName(int layer) => layer >= 0 && layer < 32 ? AssetDb.Layers[layer] ?? "" : "";

        public static Rigidbody2D L_UnityEngine_Physics2D__GetRigidbodyFromInstanceID(int instanceID) => Objects.ByInstanceId(instanceID)?.Managed as Rigidbody2D;

        public static Collider2D L_UnityEngine_Physics2D__GetColliderFromInstanceID(int instanceID) => Objects.ByInstanceId(instanceID)?.Managed as Collider2D;

        public static ContactPoint2D[] L_UnityEngine_Collision2D__CreateCollisionContacts(Collider2D collider, Collider2D otherCollider, Rigidbody2D rigidbody, Rigidbody2D otherRigidbody, bool enabled)
        {
            var a = Col(collider); var b = Col(otherCollider);
            if (a == null || b == null) return new ContactPoint2D[0];
            var ca = a.AABB.center; var cb = b.AABB.center;
            var p = new ContactPoint2D();
            p.m_Point = (ca + cb) / 2; p.m_Normal = (cb - ca).normalized;
            p.m_Collider = a.InstanceId; p.m_OtherCollider = b.InstanceId; p.m_Enabled = enabled ? 1 : 0;
            return new[] { p };
        }

        public static bool L_UnityEngine_Physics2D__get_autoSimulation() => Physics.AutoSimulation;

        public static void L_UnityEngine_Physics2D__set_autoSimulation(bool value) => Physics.AutoSimulation = value;

        public static bool L_UnityEngine_Physics2D__get_changeStopsCallbacks() => Physics.ChangeStopsCallbacks;

        public static void L_UnityEngine_Physics2D__set_changeStopsCallbacks(bool value) => Physics.ChangeStopsCallbacks = value;

        public static bool L_UnityEngine_Physics2D__Simulate(float step) { Physics.Simulate(step); return true; }

        public static void L_UnityEngine_Physics2D__IgnoreCollision(Collider2D collider1, Collider2D collider2, bool ignore)
        { var a = Col(collider1); var b = Col(collider2); if (a != null && b != null) Physics.Ignore(a, b, ignore); }

        public static bool L_UnityEngine_Physics2D__GetIgnoreCollision(Collider2D collider1, Collider2D collider2)
        { var a = Col(collider1); var b = Col(collider2); return a != null && b != null && Physics.Ignored(a, b); }

        public static bool L_UnityEngine_Collider2D__get_isTrigger(Collider2D self) => Col(self)?.IsTrigger ?? false;

        public static void L_UnityEngine_Collider2D__set_isTrigger(Collider2D self, bool value) { var c = Col(self); if (c != null) c.IsTrigger = value; }

        public static bool L_UnityEngine_Collider2D__get_usedByEffector(Collider2D self) => Col(self)?.UsedByEffector ?? false;

        public static void L_UnityEngine_Collider2D__set_usedByEffector(Collider2D self, bool value) { var c = Col(self); if (c != null) c.UsedByEffector = value; }

        public static bool L_UnityEngine_Collider2D__get_usedByComposite(Collider2D self) => false;

        public static void L_UnityEngine_Collider2D__set_usedByComposite(Collider2D self, bool value) { }

        public static float L_UnityEngine_Collider2D__get_density(Collider2D self) => Col(self)?.Density ?? 1f;

        public static void L_UnityEngine_Collider2D__set_density(Collider2D self, float value) { var c = Col(self); if (c != null) c.Density = value; }

        public static Rigidbody2D L_UnityEngine_Collider2D__get_attachedRigidbody(Collider2D self) => Col(self)?.Rigidbody?.Managed as Rigidbody2D;

        public static int L_UnityEngine_Collider2D__get_shapeCount(Collider2D self) => Col(self)?.Shapes().Count ?? 0;

        public static PhysicsMaterial2D L_UnityEngine_Collider2D__get_sharedMaterial(Collider2D self) => Col(self)?.Material;

        public static void L_UnityEngine_Collider2D__set_sharedMaterial(Collider2D self, PhysicsMaterial2D value) { var c = Col(self); if (c != null) c.Material = value; }

        public static bool L_UnityEngine_Collider2D__IsTouching(Collider2D self, Collider2D collider) { var a = Col(self); var b = Col(collider); return a != null && b != null && Physics.Touching(a, b); }

        public static bool L_UnityEngine_Collider2D__IsTouchingLayers(Collider2D self, int layerMask)
        {
            var c = Col(self);
            if (c == null) return false;
            foreach (var o in Physics.TouchingOf(c)) if ((layerMask & (1 << o.GameObject.Layer)) != 0) return true;
            return false;
        }

        public static int L_UnityEngine_Collider2D__INTERNAL_CALL_Internal_Raycast(Collider2D self, ref Vector2 direction, float distance, ref ContactFilter2D contactFilter, RaycastHit2D[] results)
        {
            var c = Col(self);
            if (c == null) return 0;
            c.Shapes();
            return Fill(Physics.Cast(c.AABB.center, Physics.PointShape, direction, distance, contactFilter, exclude: c), results);
        }

        public static int L_UnityEngine_Collider2D__INTERNAL_CALL_Internal_Cast(Collider2D self, ref Vector2 direction, ref ContactFilter2D contactFilter, float distance, bool ignoreSiblingColliders, RaycastHit2D[] results)
        {
            var c = Col(self);
            if (c == null || c.World.Count == 0 && c.Shapes().Count == 0) return 0;
            var center = c.AABB.center;
            var s = c.World[0];
            var rel = new Shape { Pts = Array.ConvertAll(s.Pts, p => p - center), R = s.R };
            return Fill(Physics.Cast(center, rel, direction, distance, contactFilter, exclude: c, excludeBody: ignoreSiblingColliders ? c.Rigidbody : null), results);
        }

        public static float L_UnityEngine_BoxCollider2D__get_edgeRadius(BoxCollider2D self) => Col(self)?.EdgeRadius ?? 0;

        public static void L_UnityEngine_BoxCollider2D__set_edgeRadius(BoxCollider2D self, float value) { var c = Col(self); if (c != null) { c.EdgeRadius = value; c.Version++; } }

        public static bool L_UnityEngine_BoxCollider2D__get_autoTiling(BoxCollider2D self) => false;

        public static void L_UnityEngine_BoxCollider2D__set_autoTiling(BoxCollider2D self, bool value) { }

        public static float L_UnityEngine_CircleCollider2D__get_radius(CircleCollider2D self) => Col(self)?.Radius ?? 0.5f;

        public static void L_UnityEngine_CircleCollider2D__set_radius(CircleCollider2D self, float value) { var c = Col(self); if (c != null) { c.Radius = value; c.Version++; } }

        public static CapsuleDirection2D L_UnityEngine_CapsuleCollider2D__get_direction(CapsuleCollider2D self) => Col(self)?.Direction ?? 0;

        public static void L_UnityEngine_CapsuleCollider2D__set_direction(CapsuleCollider2D self, CapsuleDirection2D value) { var c = Col(self); if (c != null) { c.Direction = value; c.Version++; } }

        public static Vector2[] L_UnityEngine_PolygonCollider2D__get_points(PolygonCollider2D self) { var c = Col(self); return c != null && c.Paths.Count > 0 ? (Vector2[])c.Paths[0].Clone() : new Vector2[0]; }

        public static void L_UnityEngine_PolygonCollider2D__set_points(PolygonCollider2D self, Vector2[] value)
        {
            var c = Col(self);
            if (c == null) return;
            if (c.Paths.Count == 0) c.Paths.Add(new Vector2[0]);
            c.Paths[0] = (Vector2[])(value?.Clone() ?? new Vector2[0]);
            c.Version++;
        }

        public static Vector2[] L_UnityEngine_PolygonCollider2D__GetPath(PolygonCollider2D self, int index) { var c = Col(self); return c != null && index >= 0 && index < c.Paths.Count ? (Vector2[])c.Paths[index].Clone() : new Vector2[0]; }

        public static void L_UnityEngine_PolygonCollider2D__SetPath(PolygonCollider2D self, int index, Vector2[] points)
        {
            var c = Col(self);
            if (c == null || index < 0) return;
            while (c.Paths.Count <= index) c.Paths.Add(new Vector2[0]);
            c.Paths[index] = (Vector2[])(points?.Clone() ?? new Vector2[0]);
            c.Version++;
        }

        public static int L_UnityEngine_PolygonCollider2D__get_pathCount(PolygonCollider2D self) => Col(self)?.Paths.Count ?? 0;

        public static void L_UnityEngine_PolygonCollider2D__set_pathCount(PolygonCollider2D self, int value)
        {
            var c = Col(self);
            if (c == null) return;
            while (c.Paths.Count < value) c.Paths.Add(new Vector2[0]);
            while (c.Paths.Count > value) c.Paths.RemoveAt(c.Paths.Count - 1);
            c.Version++;
        }

        public static int L_UnityEngine_PolygonCollider2D__GetTotalPointCount(PolygonCollider2D self) { int n = 0; var c = Col(self); if (c != null) foreach (var p in c.Paths) n += p.Length; return n; }

        public static Vector2[] L_UnityEngine_EdgeCollider2D__get_points(EdgeCollider2D self) => (Vector2[])(Col(self)?.Points.Clone() ?? new Vector2[0]);

        public static void L_UnityEngine_EdgeCollider2D__set_points(EdgeCollider2D self, Vector2[] value) { var c = Col(self); if (c != null) { c.Points = (Vector2[])(value?.Clone() ?? new Vector2[0]); c.Version++; } }

        public static int L_UnityEngine_EdgeCollider2D__get_pointCount(EdgeCollider2D self) => Col(self)?.Points.Length ?? 0;

        public static int L_UnityEngine_EdgeCollider2D__get_edgeCount(EdgeCollider2D self) => Math.Max(0, (Col(self)?.Points.Length ?? 0) - 1);

        public static float L_UnityEngine_EdgeCollider2D__get_edgeRadius(EdgeCollider2D self) => Col(self)?.EdgeRadius ?? 0;

        public static void L_UnityEngine_EdgeCollider2D__set_edgeRadius(EdgeCollider2D self, float value) { var c = Col(self); if (c != null) { c.EdgeRadius = value; c.Version++; } }

        public static void L_UnityEngine_Rigidbody2D__get_velocity_Injected(Rigidbody2D self, out Vector2 ret) => ret = Rb(self)?.Velocity ?? default;

        public static void L_UnityEngine_Rigidbody2D__set_velocity_Injected(Rigidbody2D self, ref Vector2 value) { var r = Rb(self); if (r != null) { r.Velocity = value; Physics.Track(r); } }

        public static float L_UnityEngine_Rigidbody2D__get_angularVelocity(Rigidbody2D self) => Rb(self)?.AngularVelocity ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_angularVelocity(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) r.AngularVelocity = value; }

        public static float L_UnityEngine_Rigidbody2D__get_rotation(Rigidbody2D self) => Rb(self)?.GameObject.Transform.Rotation.eulerAngles.z ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_rotation(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) { var t = r.GameObject.Transform; t.LocalRotation = Quaternion.Euler(0, 0, value); t.Invalidate(); } }

        public static void L_UnityEngine_Rigidbody2D__MoveRotation(Rigidbody2D self, float angle) { var r = Rb(self); if (r != null) { r.RotateTo = angle; Physics.Track(r); } }

        public static float L_UnityEngine_Rigidbody2D__get_gravityScale(Rigidbody2D self) => Rb(self)?.GravityScale ?? 1;

        public static void L_UnityEngine_Rigidbody2D__set_gravityScale(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) r.GravityScale = value; }

        public static RigidbodyType2D L_UnityEngine_Rigidbody2D__get_bodyType(Rigidbody2D self) => Rb(self)?.BodyType ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_bodyType(Rigidbody2D self, RigidbodyType2D value) { var r = Rb(self); if (r != null) r.BodyType = value; }

        public static bool L_UnityEngine_Rigidbody2D__get_simulated(Rigidbody2D self) => Rb(self)?.Simulated ?? true;

        public static void L_UnityEngine_Rigidbody2D__set_simulated(Rigidbody2D self, bool value) { var r = Rb(self); if (r != null) r.Simulated = value; }

        public static float L_UnityEngine_Rigidbody2D__get_mass(Rigidbody2D self) => Rb(self)?.Mass ?? 1;

        public static void L_UnityEngine_Rigidbody2D__set_mass(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) r.Mass = value; }

        public static float L_UnityEngine_Rigidbody2D__get_drag(Rigidbody2D self) => Rb(self)?.Drag ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_drag(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) r.Drag = value; }

        public static float L_UnityEngine_Rigidbody2D__get_angularDrag(Rigidbody2D self) => Rb(self)?.AngularDrag ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_angularDrag(Rigidbody2D self, float value) { var r = Rb(self); if (r != null) r.AngularDrag = value; }

        public static RigidbodyConstraints2D L_UnityEngine_Rigidbody2D__get_constraints(Rigidbody2D self) => Rb(self)?.Constraints ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_constraints(Rigidbody2D self, RigidbodyConstraints2D value) { var r = Rb(self); if (r != null) r.Constraints = value; }

        public static bool L_UnityEngine_Rigidbody2D__get_freezeRotation(Rigidbody2D self) => ((Rb(self)?.Constraints ?? 0) & RigidbodyConstraints2D.FreezeRotation) != 0;

        public static void L_UnityEngine_Rigidbody2D__set_freezeRotation(Rigidbody2D self, bool value)
        { var r = Rb(self); if (r != null) r.Constraints = value ? r.Constraints | RigidbodyConstraints2D.FreezeRotation : r.Constraints & ~RigidbodyConstraints2D.FreezeRotation; }

        public static bool L_UnityEngine_Rigidbody2D__get_fixedAngle(Rigidbody2D self) => L_UnityEngine_Rigidbody2D__get_freezeRotation(self);

        public static void L_UnityEngine_Rigidbody2D__set_fixedAngle(Rigidbody2D self, bool value) => L_UnityEngine_Rigidbody2D__set_freezeRotation(self, value);

        public static bool L_UnityEngine_Rigidbody2D__get_useFullKinematicContacts(Rigidbody2D self) => Rb(self)?.UseFullKinematicContacts ?? false;

        public static void L_UnityEngine_Rigidbody2D__set_useFullKinematicContacts(Rigidbody2D self, bool value) { var r = Rb(self); if (r != null) r.UseFullKinematicContacts = value; }

        public static RigidbodyInterpolation2D L_UnityEngine_Rigidbody2D__get_interpolation(Rigidbody2D self) => Rb(self)?.Interpolation ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_interpolation(Rigidbody2D self, RigidbodyInterpolation2D value) { var r = Rb(self); if (r != null) r.Interpolation = value; }

        public static RigidbodySleepMode2D L_UnityEngine_Rigidbody2D__get_sleepMode(Rigidbody2D self) => Rb(self)?.SleepMode ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_sleepMode(Rigidbody2D self, RigidbodySleepMode2D value) { var r = Rb(self); if (r != null) r.SleepMode = value; }

        public static CollisionDetectionMode2D L_UnityEngine_Rigidbody2D__get_collisionDetectionMode(Rigidbody2D self) => Rb(self)?.Detection ?? 0;

        public static void L_UnityEngine_Rigidbody2D__set_collisionDetectionMode(Rigidbody2D self, CollisionDetectionMode2D value) { var r = Rb(self); if (r != null) r.Detection = value; }

        public static bool L_UnityEngine_Rigidbody2D__IsSleeping(Rigidbody2D self) => false;

        public static bool L_UnityEngine_Rigidbody2D__IsAwake(Rigidbody2D self) => true;

        public static void L_UnityEngine_Rigidbody2D__Sleep(Rigidbody2D self) { }

        public static void L_UnityEngine_Rigidbody2D__WakeUp(Rigidbody2D self) { }

        public static void L_UnityEngine_Rigidbody2D__AddForce_Injected(Rigidbody2D self, ref Vector2 force, ForceMode2D mode)
        {
            var r = Rb(self);
            if (r == null || r.BodyType != RigidbodyType2D.Dynamic) return;
            r.Velocity += mode == ForceMode2D.Impulse ? force / Math.Max(1e-6f, r.Mass) : force / Math.Max(1e-6f, r.Mass) * Clock.FixedDeltaTime;
            Physics.Track(r);
        }

        public static void L_UnityEngine_Rigidbody2D__AddTorque(Rigidbody2D self, float torque, ForceMode2D mode) { }

        public static int L_UnityEngine_Rigidbody2D__get_attachedColliderCount(Rigidbody2D self)
        {
            var r = Rb(self);
            int n = 0;
            if (r != null) foreach (var o in Objects.Live()) if (o is NCollider2D c && c.Rigidbody == r) n++;
            return n;
        }

        public static int L_UnityEngine_Rigidbody2D__GetAttachedColliders(Rigidbody2D self, Collider2D[] results)
        {
            var r = Rb(self);
            var l = new List<NCollider2D>();
            if (r != null) foreach (var o in Objects.Live()) if (o is NCollider2D c && c.Rigidbody == r) l.Add(c);
            return Fill(l, results);
        }

        public static bool L_UnityEngine_Rigidbody2D__IsTouching(Rigidbody2D self, Collider2D collider)
        {
            var r = Rb(self); var b = Col(collider);
            if (r == null || b == null) return false;
            foreach (var o in Physics.TouchingOf(b)) if (o.Rigidbody == r) return true;
            return false;
        }

        public static bool L_UnityEngine_Rigidbody2D__IsTouchingLayers(Rigidbody2D self, int layerMask)
        {
            var r = Rb(self);
            if (r == null) return false;
            foreach (var o in Objects.Live())
                if (o is NCollider2D c && c.Rigidbody == r && L_UnityEngine_Collider2D__IsTouchingLayers((Collider2D)c.Managed, layerMask)) return true;
            return false;
        }

    }
}
