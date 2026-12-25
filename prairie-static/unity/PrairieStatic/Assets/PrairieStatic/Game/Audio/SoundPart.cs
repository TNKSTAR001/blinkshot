using PrairieStatic.Sim;

namespace PrairieStatic.Game.Audio
{
    /// <summary>
    /// One family of sounds. Lasting sounds follow from the state of the simulation every frame, so a loaded chase sounds right at once; events only
    /// start things that happen once.
    /// </summary>
    internal abstract class SoundPart
    {
        /// <summary>A session has started; Scene.Sim is set.</summary>
        public virtual void Open(SoundScene s) { }
        public virtual void Frame(SoundScene s) { }
        public virtual void Event(SoundScene s, in SimEvent e) { }
        /// <summary>The session is over. The field has already dropped every emitter.</summary>
        public virtual void Close() { }
    }
}
