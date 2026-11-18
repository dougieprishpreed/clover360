using System;
using UnityEngine;

namespace Unity360.Engine
{
    public static partial class Icalls
    {

        public static void ScriptableMessages(ScriptableObject so)
        {
            var t = so.GetType();
            foreach (var name in new[] { "Awake", "OnEnable" })
            {
                var m = MessageSet.Find(t, name);
                if (m == null) continue;
                try { m.Invoke(so, null); }
                catch (System.Reflection.TargetInvocationException e) { Exceptions.Report(e.InnerException, Objects.Of(so), name); }
            }
        }



    }
}
