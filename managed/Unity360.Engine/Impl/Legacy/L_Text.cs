using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using UnityEngine;
using UObject = UnityEngine.Object;

#pragma warning disable CS0162, CS0168, CS0219, CS8321
namespace Unity360.Engine
{
    public static unsafe partial class Icalls
    {
        public static Material L_UnityEngine_Font__get_material(Font self) { var m = FontMaterial(self); FontState.Of(self); return m; }

        public static void L_UnityEngine_Font__set_material(Font self, Material value) => Props.Set(self, "material", value, "engine Font.material");

        public static bool L_UnityEngine_Font__get_dynamic(Font self) => FontState.Of(self)?.TT != null;

        public static bool L_UnityEngine_Font__HasCharacter(Font self, char c) => FontState.Of(self)?.TT?.Has(c) ?? false;

        public static string[] L_UnityEngine_Font__get_fontNames(Font self)
        {
            var l = Tree.List((Objects.Of(self) as NAsset)?.Source?.Tree, "m_FontNames");
            return l.ConvertAll(x => x as string ?? "").ToArray();
        }

        public static int L_UnityEngine_Font__get_fontSize(Font self) => (int)Tree.Float((Objects.Of(self) as NAsset)?.Source?.Tree, "m_FontSize", 16);

        public static int L_UnityEngine_Font__get_ascent(Font self) { var s = FontState.Of(self); return (int)Math.Round(s?.Ascent(L_UnityEngine_Font__get_fontSize(self)) ?? 0); }

        public static int L_UnityEngine_Font__get_lineHeight(Font self) { var s = FontState.Of(self); return (int)Math.Round(s?.LineHeight(L_UnityEngine_Font__get_fontSize(self)) ?? 0); }

        public static void L_UnityEngine_Font__RequestCharactersInTexture(Font self, string characters, int size, FontStyle style)
        {
            var s = FontState.Of(self);
            if (s == null || characters == null) return;
            if (size == 0) size = L_UnityEngine_Font__get_fontSize(self);
            foreach (char c in characters) s.Get(c, size, style);
            FontState.NotifyRebuilds();
        }

        public static bool L_UnityEngine_Font__GetCharacterInfo(Font self, char ch, out CharacterInfo info, int size, FontStyle style)
        {
            info = default;
            var s = FontState.Of(self);
            if (s == null) return false;
            if (size == 0) size = L_UnityEngine_Font__get_fontSize(self);
            if (!s.Glyphs.TryGetValue((ch, size, style), out info)) return false;
            return true;
        }

        public static CharacterInfo[] L_UnityEngine_Font__get_characterInfo(Font self) => FontState.Of(self) is FontState fs ? new List<CharacterInfo>(fs.Glyphs.Values).ToArray() : new CharacterInfo[0];

        public static void L_UnityEngine_Font__set_characterInfo(Font self, CharacterInfo[] value) { }

        public static void L_UnityEngine_TextGenerator__Init(TextGenerator self) => TextGenState.Of(self);

        public static void L_UnityEngine_TextGenerator__Dispose_cpp(TextGenerator self) { }

        public static bool L_UnityEngine_TextGenerator__INTERNAL_CALL_Populate_Internal_cpp(TextGenerator self, string str, Font font, ref Color color, int fontSize, float scaleFactor,
            float lineSpacing, FontStyle style, bool richText, bool resizeTextForBestFit, int resizeTextMinSize, int resizeTextMaxSize, int verticalOverFlow, int horizontalOverflow,
            bool updateBounds, TextAnchor anchor, float extentsX, float extentsY, float pivotX, float pivotY, bool generateOutOfBounds, bool alignByGeometry, out uint error)
        {
            error = 0;
            if (font == null) { error = 4; return false; }
            return TextGenState.Of(self).Populate(str, font, color, fontSize, scaleFactor, lineSpacing, style, richText, resizeTextForBestFit, resizeTextMinSize, resizeTextMaxSize,
                verticalOverFlow, horizontalOverflow, anchor, extentsX, extentsY, pivotX, pivotY);
        }

        public static void L_UnityEngine_TextGenerator__INTERNAL_get_rectExtents(TextGenerator self, out Rect value) => value = TextGenState.Of(self).Extents;

        public static int L_UnityEngine_TextGenerator__get_vertexCount(TextGenerator self) => TextGenState.Of(self).Verts.Count;

        public static void L_UnityEngine_TextGenerator__GetVerticesInternal(TextGenerator self, object vertices) { if (vertices is List<UIVertex> l) { l.Clear(); l.AddRange(TextGenState.Of(self).Verts); } }

        public static UIVertex[] L_UnityEngine_TextGenerator__GetVerticesArray(TextGenerator self) => TextGenState.Of(self).Verts.ToArray();

        public static int L_UnityEngine_TextGenerator__get_characterCount(TextGenerator self) => TextGenState.Of(self).Chars.Count;

        public static void L_UnityEngine_TextGenerator__GetCharactersInternal(TextGenerator self, object characters) { if (characters is List<UICharInfo> l) { l.Clear(); l.AddRange(TextGenState.Of(self).Chars); } }

        public static UICharInfo[] L_UnityEngine_TextGenerator__GetCharactersArray(TextGenerator self) => TextGenState.Of(self).Chars.ToArray();

        public static int L_UnityEngine_TextGenerator__get_lineCount(TextGenerator self) => TextGenState.Of(self).Lines.Count;

        public static void L_UnityEngine_TextGenerator__GetLinesInternal(TextGenerator self, object lines) { if (lines is List<UILineInfo> l) { l.Clear(); l.AddRange(TextGenState.Of(self).Lines); } }

        public static UILineInfo[] L_UnityEngine_TextGenerator__GetLinesArray(TextGenerator self) => TextGenState.Of(self).Lines.ToArray();

        public static int L_UnityEngine_TextGenerator__get_fontSizeUsedForBestFit(TextGenerator self) => TextGenState.Of(self).FontSizeUsed;

    }
}
