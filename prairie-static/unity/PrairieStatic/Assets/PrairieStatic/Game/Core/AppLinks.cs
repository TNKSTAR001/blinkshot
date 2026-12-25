using System;
using System.Collections.Generic;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>Something the application has to tell the player, in plain words: a save that had to be repaired, a chase that could not be opened.</summary>
    public struct Notice
    {
        /// <summary>One or two short sentences, ready to print. Title may be null.</summary>
        public string Title, Text;
        public float Seconds;
    }

    /// <summary>
    /// Filled by the application, emptied by the interface, which shows one slip at a time on any page. Whatever nobody takes within a few seconds is shown
    /// as a caption, so nothing is lost while an interface is missing.
    /// </summary>
    public sealed class NoticeBoard
    {
        readonly Queue<Notice> _waiting = new Queue<Notice>(4);
        public int Count => _waiting.Count;
        public void Post(string title, string text, float seconds = 7f) { if (_waiting.Count < 8) _waiting.Enqueue(new Notice { Title = title, Text = text, Seconds = seconds }); }
        public bool TryTake(out Notice notice) { if (_waiting.Count == 0) { notice = default; return false; } notice = _waiting.Dequeue(); return true; }
    }

    /// <summary>
    /// The pictures themselves. A PhotoRecord holds the facts (time, score, subject); the developed image is found here by the same id, for the chase that is
    /// running or being reviewed.
    /// </summary>
    public interface IPhotoAlbum
    {
        /// <summary>Null while the picture is developing, when the device cannot make one, or when its file is gone. Show the facts without it.</summary>
        Texture Picture(int photoId);
        /// <summary>JPEG on disk, or null.</summary>
        string FileOf(int photoId);
    }

    /// <summary>What "continue" would bring back. Null in GameContext.Saved when there is nothing to pick up.</summary>
    public sealed class SavedChase
    {
        public string ScenarioId, Title; public ulong Seed;
        /// <summary>Local clock in the chase, seconds after midnight, and seconds of play so far.</summary>
        public double Clock, Played;
        /// <summary>When it was written, in the player's own time.</summary>
        public DateTime SavedAt;
    }
}
