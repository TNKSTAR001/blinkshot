namespace PrairieStatic.Sim
{
    /// <summary>Visits named fields for either saving or loading, so the two directions can never list different members.</summary>
    internal readonly struct StateSync
    {
        readonly SaveNode _node; readonly bool _saving;
        public StateSync(SaveNode node, bool saving) { _node = node; _saving = saving; }
        public void Sync(string key, ref float v) { if (_saving) _node.Set(key, v); else v = _node.GetFloat(key, v); }
        public void Sync(string key, ref double v) { if (_saving) _node.Set(key, v); else v = _node.GetDouble(key, v); }
        public void Sync(string key, ref int v) { if (_saving) _node.Set(key, v); else v = _node.GetInt(key, v); }
        public void Sync(string key, ref bool v) { if (_saving) _node.Set(key, v); else v = _node.GetBool(key, v); }
        public void Sync(string key, ref Vec2 v) { if (_saving) _node.Set(key, v); else v = _node.GetVec2(key, v); }
        public void Sync(string key, SimRandom r) { if (_saving) _node.Set(key, r); else _node.GetRandom(key, r); }
        public StateSync Child(string key) => new StateSync(_saving ? _node.Object(key) : _node[key], _saving);
    }
}
