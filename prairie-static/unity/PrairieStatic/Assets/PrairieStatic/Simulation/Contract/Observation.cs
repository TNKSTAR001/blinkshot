using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    // ---------------------------------------------------------------- radar

    [Serializable]
    public sealed class RadarSiteDef
    {
        public int Id; public string Code, Name; public Vec3 Position; public float AntennaHeight;
        /// <summary>Half-power beam width deg, gate spacing m, range m, Nyquist velocity m/s, seconds per tilt.</summary>
        public float BeamWidth, GateSpacing, MaxRange, Nyquist, SecondsPerTilt; public float[] Tilts; public int RaysPerScan; public bool Mobile;
    }
    public enum RadarProduct : byte { Reflectivity, Velocity, StormRelativeVelocity, CorrelationCoefficient, SpectrumWidth, RainTotal }

    /// <summary>One completed sweep. Arrays are [ray * Gates + gate]; rays start at north and run clockwise.</summary>
    [Serializable]
    public sealed class RadarScan
    {
        public int SiteId, Index; public float Tilt; public double StartTime, EndTime; public int Rays, Gates; public float GateSpacing, FirstGate;
        /// <summary>dBZ, m/s away positive (already folded at Nyquist), 0..1 correlation, m/s width. float.NaN = no signal.</summary>
        public float[] Reflectivity, Velocity, Correlation, Width;
        public List<RadarMarker> Markers = new List<RadarMarker>();
        /// <summary>Time a given ray was sampled.</summary>
        public double RayTime(int ray) => StartTime + (EndTime - StartTime) * ray / Math.Max(1, Rays);
    }
    public enum RadarMarkerKind : byte { Rotation, TornadicRotation, DebrisSignature, HailCore }
    [Serializable] public struct RadarMarker { public RadarMarkerKind Kind; public Vec2 Position; public float BeamHeight, Strength, Confidence, Diameter; public Vec2 Motion; public double Time; }
    public interface IRadar : ISimSystem
    {
        IReadOnlyList<RadarSiteDef> Sites { get; }
        /// <summary>Completed scans oldest first. A scan is not visible to players until it completes.</summary>
        IReadOnlyList<RadarScan> Scans(int siteId);
        RadarScan Latest(int siteId, float tilt);
        /// <summary>Beam centre height above ground at a range, m, with 4/3 earth refraction.</summary>
        float BeamHeight(int siteId, float tilt, float range);
        bool SiteOnline(int siteId);
    }

    // ---------------------------------------------------------------- probes and stations

    public enum ProbeStatus : byte { InVehicle, Carried, Placing, Deployed, Displaced, Retrieved, Destroyed }
    [Flags] public enum SampleFlags : byte { None = 0, Stale = 1, WindSensorFailed = 2, PressureFailed = 4, OutOfRange = 8, Obstructed = 16, Interpolated = 32, Clipped = 64 }

    /// <summary>What an instrument reported: delayed, filtered and noisy. Compare with AtmosphereSample to see the error.</summary>
    [Serializable]
    public struct InstrumentSample
    {
        public double Time; public Vec3 Position; public float WindSpeed, WindFromDeg, Gust, Pressure, Temperature, Dewpoint, RainRate; public SampleFlags Flags;
    }
    [Serializable]
    public sealed class ProbeState
    {
        public int Id; public string Model, Name; public ProbeStatus Status; public Pose3 Pose; public int Vehicle = -1, Slot = -1;
        public double DeployedAt; public float Battery, Signal, Health; public bool CameraLive;
        public InstrumentSample Latest, LastGood; public List<InstrumentSample> Log = new List<InstrumentSample>();
        /// <summary>Records for this deployment.</summary>
        public float PeakGust, PeakGustFromDeg, MinPressure, BaselinePressure; public double PeakGustTime, MinPressureTime; public int DeployEvent; public string FailReason;
    }
    /// <summary>Roof weather station on a vehicle or a fixed mast.</summary>
    [Serializable]
    public sealed class StationState
    {
        public int Id; public EntityRef Mount; public Vec3 LocalPosition; public InstrumentSample Latest, LastGood; public float PeakGust; public bool Failed; public List<InstrumentSample> Log = new List<InstrumentSample>();
    }
    [Serializable] public sealed class TowerCameraDef { public int Id; public string Name; public Vec3 Position; public float Heading, Pitch, FieldOfView; public int PowerNode; public int Structure = -1; }
    [Serializable] public struct TowerCameraState { public bool Live; public double FrozenAt; public float LensWater, Damage; public int LastEvent; public float Heading, Pitch, FieldOfView; }
    public interface IInstruments : ISimSystem
    {
        IReadOnlyList<ProbeState> Probes { get; }
        IReadOnlyList<StationState> Stations { get; }
        IReadOnlyList<TowerCameraState> Cameras { get; }
        /// <summary>Checks a placement before committing: slope, surface, water, clearance, signal.</summary>
        bool CanPlace(int probe, in Vec3 position, out string reason);
        bool Place(int probe, in Vec3 position, float heading, EntityRef by);
        bool PickUp(int probe, EntityRef by);
        bool Stow(int probe, int vehicle, int slot);
        /// <summary>Handheld anemometer reading at a person's hand.</summary>
        InstrumentSample ReadHandheld(in Vec3 position);
        float SignalAt(in Vec3 from, in Vec3 to);
    }

    // ---------------------------------------------------------------- photography

    [Serializable]
    public struct PhotoSettings
    {
        /// <summary>35 mm equivalent focal length mm, f-number, shutter s, ISO, focus distance m, exposure compensation EV.</summary>
        public float FocalLength, Aperture, Shutter, Iso, FocusDistance, ExposureBias; public bool Tripod, Stabilized;
        public static PhotoSettings Default => new PhotoSettings { FocalLength = 35f, Aperture = 5.6f, Shutter = 1f / 125f, Iso = 400f, FocusDistance = 1000f, Stabilized = true };
        public float VerticalFovRadians => 2f * MathF.Atan(12f / MathF.Max(8f, FocalLength));
    }
    [Flags] public enum PhotoSubject : ushort { None = 0, Tornado = 1, MultipleVortex = 2, Satellite = 4, WallCloud = 8, Lightning = 16, Supercell = 32, Damage = 64, Probe = 128, Landmark = 256, Vehicle = 512, HorizontalVortex = 1024, Fire = 2048, RainShaft = 4096 }
    [Serializable]
    public sealed class PhotoRecord
    {
        public int Id; public double Time; public Pose3 Camera; public float Aspect; public PhotoSettings Settings; public PhotoSubject Subjects;
        /// <summary>0..1 parts of the score; Novelty falls for near-duplicates.</summary>
        public float Composition, Visibility, Exposure, Sharpness, Rarity, Science, Novelty; public float Score, Value; public string Title; public int EventId; public int VortexId; public float SubjectDistance;
    }
    public interface IPhotos : ISimSystem
    {
        IReadOnlyList<PhotoRecord> Photos { get; }
        PhotoRecord Take(in Pose3 camera, float aspect, in PhotoSettings settings, EntityRef by);
        /// <summary>Live framing advice for the viewfinder without recording anything.</summary>
        PhotoRecord Evaluate(in Pose3 camera, float aspect, in PhotoSettings settings);
        /// <summary>Exposure value of the scene in a direction, EV100.</summary>
        float MeterScene(in Pose3 camera);
    }
}
