using System;
using UnityEngine;

namespace Unity360.Engine
{
    public static partial class Icalls
    {
        // TextAsset contents are m_Script: raw bytes (converter v2 writes them
        // as bytes; older data has a string with the same UTF-8 bytes). Unity
        // decodes `text` as UTF-8 and keeps a BOM character if present.
        static byte[] TextAssetBytes(TextAsset self)
        {
            var v = Tree.Get(AssetSource(self)?.Tree, "m_Script");
            return v switch
            {
                byte[] b => b,
                string s => System.Text.Encoding.UTF8.GetBytes(s),
                _ => null,
            };
        }



        // new TextAsset() from script: a run-time asset with no contents.
    }
}
