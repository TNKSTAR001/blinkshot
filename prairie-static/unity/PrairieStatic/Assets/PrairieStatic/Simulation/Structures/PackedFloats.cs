using System;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Stores records of floats exactly but compactly: values are regrouped field by field and byte by byte, so fields that are the same for
    /// most records (untouched parts of a building) become long runs that the save's run-length packing removes.
    /// </summary>
    internal static class PackedFloats
    {
        public static void Set(SaveNode node, string key, float[] records, int fields)
        {
            int n = records.Length / Math.Max(1, fields); var raw = new byte[records.Length * 4]; Buffer.BlockCopy(records, 0, raw, 0, raw.Length); var planes = new byte[raw.Length]; int o = 0;
            for (int f = 0; f < fields; f++) for (int b = 0; b < 4; b++) for (int i = 0; i < n; i++) planes[o++] = raw[(i * fields + f) * 4 + b]; node.SetBytes(key, planes);
        }
        /// <summary>Null when the key is missing or holds a different number of values.</summary>
        public static float[] Get(SaveNode node, string key, int records, int fields)
        {
            byte[] planes = node.GetBytes(key); if (planes == null || planes.Length != records * fields * 4) return null; var raw = new byte[planes.Length]; int o = 0;
            for (int f = 0; f < fields; f++) for (int b = 0; b < 4; b++) for (int i = 0; i < records; i++) raw[(i * fields + f) * 4 + b] = planes[o++]; var v = new float[records * fields]; Buffer.BlockCopy(raw, 0, v, 0, raw.Length); return v;
        }
    }
}
