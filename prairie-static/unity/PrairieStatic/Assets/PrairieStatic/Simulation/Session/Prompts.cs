namespace PrairieStatic.Sim
{
    /// <summary>
    /// The context button belongs to the player controller, which knows doors, probes and gear. A session system that has something for the same button (a generator, a person to help) offers it only
    /// when the controller has nothing, and takes its own offer back when it no longer holds.
    /// </summary>
    internal struct PromptOffer
    {
        EntityRef _target; bool _on;
        public bool Offered => _on;

        /// <summary>Returns true when the button now means this offer.</summary>
        public bool Show(SimContext ctx, string text, EntityRef target)
        {
            PlayerState p = ctx.Player.State; bool mine = p.Prompt == PlayerAction.Interact && p.PromptTarget.Equals(target); if (p.Prompt != PlayerAction.None && !mine) { _on = false; return false; }
            p.Prompt = PlayerAction.Interact; p.PromptText = text; p.PromptTarget = target; _target = target; _on = true; return true;
        }
        public void Hide(SimContext ctx)
        {
            if (!_on) return; _on = false; PlayerState p = ctx.Player.State; if (p.Prompt == PlayerAction.Interact && p.PromptTarget.Equals(_target)) { p.Prompt = PlayerAction.None; p.PromptText = null; p.PromptTarget = EntityRef.None; }
        }
        /// <summary>True when the player pressed the button for this offer this tick.</summary>
        public bool Taken(SimContext ctx) => _on && ctx.Command.Action == PlayerAction.Interact && ctx.Player.State.Mode == PlayerMode.OnFoot;
        public void Save(SaveNode n, string key) { if (_on) n.Set(key, _target); }
        public void Load(SaveNode n, string key) { _on = n.Has(key); _target = n.GetEntity(key); }
    }
}
