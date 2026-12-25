using UnityEngine;

namespace PrairieStatic.Game.Rendering
{
    /// <summary>
    /// Shader globals shared by every pass. Each has exactly one owner that sets it once per frame; everyone else only reads. The matching
    /// declarations live in Shaders/Include/PrairieLighting.hlsl. All colours and intensities are linear, in the scene unit: 1.0 is the
    /// luminance of a white card in the open under the evening sky at exposure 0.
    /// </summary>
    public static class PsGlobals
    {
        static int Id(string n) => Shader.PropertyToID(n);

        // --- clock (owner: FrameLighting)
        /// <summary>x simulation time modulo 3600 s, y simulated seconds this frame, z real time modulo 3600 s, w frame index modulo 1024.</summary>
        public static readonly int Time = Id("_PsTime");

        // --- light (owner: FrameLighting, from the storm's sky)
        /// <summary>xyz direction toward the sun, w 0..1 how much of the disc is above the horizon.</summary>
        public static readonly int SunDir = Id("_PsSunDir");
        /// <summary>rgb irradiance of direct sun on a surface facing it, before cloud shadow.</summary>
        public static readonly int SunColor = Id("_PsSunColor");
        /// <summary>1 x 1 texture, r = linear exposure multiplier. Adapts on the GPU so nothing has to be read back. Only the finish pass and lens effects need it.</summary>
        public static readonly int ExposureTex = Id("_PsExposureTex");

        // --- storm (owner: StormRenderer)
        /// <summary>Panorama of sky, storm and a simple ground, with mips for roughness; and the same convolved for diffuse light. Look both up through PsEnvUv(direction) in PrairieAir.hlsl.</summary>
        public static readonly int EnvironmentTex = Id("_PsEnvTex"), IrradianceTex = Id("_PsIrradianceTex");
        /// <summary>Sun transmittance through cloud over the ground; world xz to uv: xy scale, zw offset. _PsCloudShadowParams.x is the height the map is defined at, y the horizontal shift per metre of height (x), z (z).</summary>
        public static readonly int CloudShadowTex = Id("_PsCloudShadowTex"), CloudShadowRect = Id("_PsCloudShadowRect"), CloudShadowParams = Id("_PsCloudShadowParams");

        // --- small lights and flashes (owner: LightField)
        public static readonly int LightCount = Id("_PsLightCount"), LightPosRange = Id("_PsLightPosRange"), LightColorInner = Id("_PsLightColorInner"), LightDirOuter = Id("_PsLightDirOuter");
        public static readonly int FlashCount = Id("_PsFlashCount"), FlashPosRange = Id("_PsFlashPosRange"), FlashColor = Id("_PsFlashColor");

        // --- air and ground (owner: EnvironmentFields)
        /// <summary>Wind near the camera and far out: rg horizontal wind m/s divided by 100, b gust departure divided by 50, a turbulence divided by 25. Rect: xy scale, zw offset from world xz.</summary>
        public static readonly int WindNearTex = Id("_PsWindNearTex"), WindNearRect = Id("_PsWindNearRect"), WindFarTex = Id("_PsWindFarTex"), WindFarRect = Id("_PsWindFarRect");
        /// <summary>r surface wetness, g soil moisture, b standing water depth m (0..1), a hail cover.</summary>
        public static readonly int GroundTex = Id("_PsGroundTex"), GroundRect = Id("_PsGroundRect");
        /// <summary>From GroundDamageMap, read through PsDamage: r lodging, g direction, b scour, a burn. An array of two: full detail round the camera (wraps; DamageWindow holds centre, half size), the whole map at a quarter.</summary>
        public static readonly int DamageTex = Id("_PsDamageTex"), DamageRect = Id("_PsDamageRect"), DamageWindow = Id("_PsDamageWindow");
        /// <summary>Weather at the camera: x rain mm/h, y hail mm/h, z dust g/m3, w temperature minus dew point K.</summary>
        public static readonly int LocalWeather = Id("_PsLocalWeather");
        /// <summary>Fine gusts carried by the sampled wind, read only through PsWind: tiling pattern, seconds each of its two generations has drifted and their weights, and where they were laid down.</summary>
        public static readonly int GustTex = Id("_PsGustTex"), GustDrift = Id("_PsGustDrift"), GustPlace = Id("_PsGustPlace"), GustAxis = Id("_PsGustAxis");
        /// <summary>Shape and planting of the land (owner: Ground), read only through LandCommon.hlsl: height on a 1 m window round the camera and 8 m over the district, room for crops, fields per cell, field table, tiling noise.</summary>
        public static readonly int LandNearTex = Id("_PsLandNearTex"), LandHeightTex = Id("_PsLandHeightTex"), LandMaskTex = Id("_PsLandMaskTex"), LandFieldTex = Id("_PsLandFieldTex"), LandTableTex = Id("_PsLandTableTex"), LandNoiseTex = Id("_PsLandNoiseTex"),
            LandKindTex = Id("_PsLandKindTex"), LandYardTex = Id("_PsLandYardTex");
        public static readonly int LandNearRect = Id("_PsLandNearRect"), LandHeightRect = Id("_PsLandHeightRect"), LandMaskRect = Id("_PsLandMaskRect"), LandFieldRect = Id("_PsLandFieldRect"), LandFieldSize = Id("_PsLandFieldSize");

        /// <summary>How plants thin out with distance (owner: Vegetation). View: size of a pixel at 1 m, share of stems kept far away, distances over which they thin out. Sink: m the sheet under the heads lies below their tops at the eye, where whole stems end and where single heads end, and that last distance. Near: distance at which the sheet begins and at which whole stems end.</summary>
        public static readonly int CropView = Id("_PsCropView"), CropSink = Id("_PsCropSink"), CropNear = Id("_PsCropNear");

        /// <summary>Scale and offset that turn world (x, z) into 0..1 over a rectangle.</summary>
        public static Vector4 RectToUv(float minX, float minZ, float sizeX, float sizeZ) => new Vector4(1f / sizeX, 1f / sizeZ, -minX / sizeX, -minZ / sizeZ);
    }
}
