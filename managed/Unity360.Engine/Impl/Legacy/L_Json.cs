using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static string L_UnityEngine_JsonUtility__ToJson(object obj, bool prettyPrint) => Json.ToJson(obj, prettyPrint);

        public static object L_UnityEngine_JsonUtility__FromJson(string json, Type type) => Json.FromJson(json, type);

        public static void L_UnityEngine_JsonUtility__FromJsonOverwrite(string json, object objectToOverwrite) => Json.Overwrite(json, objectToOverwrite);

    }
}
