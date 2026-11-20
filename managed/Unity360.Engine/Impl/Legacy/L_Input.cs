using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static bool L_UnityEngine_Input__GetKeyString(string name) => Inputs.Key(Inputs.Code(name));

        public static bool L_UnityEngine_Input__GetKeyUpString(string name) => Inputs.KeyReleased(Inputs.Code(name));

        public static bool L_UnityEngine_Input__GetKeyDownString(string name) => Inputs.KeyPressed(Inputs.Code(name));

        public static bool L_UnityEngine_Input__GetButton(string buttonName) => Inputs.Button(buttonName, 0);

        public static bool L_UnityEngine_Input__GetButtonDown(string buttonName) => Inputs.Button(buttonName, 1);

        public static bool L_UnityEngine_Input__GetButtonUp(string buttonName) => Inputs.Button(buttonName, -1);

        public static float L_UnityEngine_Input__GetAxis(string axisName) => Inputs.AxisRaw(axisName, true);

        public static float L_UnityEngine_Input__GetAxisRaw(string axisName) => Inputs.AxisRaw(axisName, false);

        /// <summary>Whether a mouse is there: false on the console (Unity's Xbox players report none), so UGUI's
        /// StandaloneInputModule skips its mouse events (a GraphicRaycaster pass over every canvas each frame).</summary>
        public static bool MousePresent = true;
        public static bool L_UnityEngine_Input__get_mousePresent() => MousePresent;

        public static void L_UnityEngine_Input__INTERNAL_get_mousePosition(out Vector3 value) => value = new Vector3(Inputs.Current.Mouse.x, Inputs.Current.Mouse.y, 0);

        public static void L_UnityEngine_Input__INTERNAL_get_mouseScrollDelta(out Vector2 value) => value = Vector2.zero;

        public static string L_UnityEngine_Input__get_inputString() => "";

        public static bool L_UnityEngine_Input__get_touchSupported() => false;

        public static string L_UnityEngine_Input__get_compositionString() => "";

    }
}
