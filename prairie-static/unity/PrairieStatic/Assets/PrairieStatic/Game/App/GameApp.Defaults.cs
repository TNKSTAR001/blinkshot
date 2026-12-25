using System;
using System.IO;
using PrairieStatic.Game.App;
using PrairieStatic.Sim;
using UnityEngine;

namespace PrairieStatic.Game
{
    /// <summary>What the product uses where a host or a test has not brought its own.</summary>
    public sealed partial class GameApp
    {
        PhotoLab _photos; DeveloperOverlay _overlay;

#if PS_NO_SESSION
        IWorldSource DefaultWorlds() => new NoWorlds();
#else
        IWorldSource DefaultWorlds() => new SimWorlds(_automated);
#endif
        // The last two symbols only exist while the session module is being written.
#if PS_NO_SESSION || PS_NO_CAREER
        ISaves DefaultSaves() { Debug.LogWarning("This build keeps no saves."); return new MemorySaves(); }
#else
        ISaves DefaultSaves() => new DiskSaves(Path.Combine(_info?.DataPath ?? Application.persistentDataPath, "saves"));
#endif
#if PS_NO_SESSION || PS_NO_DRIVER
        Func<string, IPilot> DefaultPilots() => null;
#else
        Func<string, IPilot> DefaultPilots() => decision => new ScriptedPilot(decision);
#endif

        PhotoLab MakePhotos() { var p = new PhotoLab(_info, _automated || string.IsNullOrEmpty(_info.DataPath) ? null : Path.Combine(_info.DataPath, "photos")); _g.Album = p; return p; }
        DeveloperOverlay MakeOverlay() => new DeveloperOverlay(transform);
        void ExposePhoto(bool on) => _busyWithPhoto = on;
    }

    namespace App
    {
        /// <summary>For builds without the session module: every scenario is unknown, so the pages run and nothing else does.</summary>
        public sealed class NoWorlds : IWorldSource
        {
            public string DefaultScenario => "bridge_at_dusk"; public ScenarioDef Scenario(string id) => null;
            public IWorld Create(ScenarioDef scenario) => throw new NotSupportedException("This build has no session module."); public IWorld Load(SaveNode save) => throw new NotSupportedException("This build has no session module.");
        }
    }
}
