using TMPro;
using UnityEngine;

namespace PrairieStatic.Game.Ui
{
    /// <summary>The five faces, by name. The Unity project keeps generated TextMeshPro assets beside the .ttf files; the preview runner answers to the same names.</summary>
    public sealed class Fonts
    {
        static readonly string[] Names = { "BarlowCondensed-Regular", "BarlowCondensed-Medium", "BarlowCondensed-SemiBold", "FieldbookMono-Regular", "FieldbookMono-Medium" };
        readonly TMP_FontAsset[] _faces = new TMP_FontAsset[Names.Length];

        public Fonts()
        {
            for (int i = 0; i < Names.Length; i++)
            {
                TMP_FontAsset f = Resources.Load<TMP_FontAsset>("Fonts/" + Names[i] + " SDF"); if (f == null) f = Resources.Load<TMP_FontAsset>("Fonts/" + Names[i]);
                if (f == null) Debug.LogError("No TextMeshPro font asset for " + Names[i] + " under Resources/Fonts"); _faces[i] = f;
            }
        }
        public TMP_FontAsset Get(Face face) => _faces[(int)face];
    }
}
