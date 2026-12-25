using System;

namespace PrairieStatic.Sim
{
    /// <summary>The vehicles that exist. Chassis numbers live in VehicleDefs.Chassis.cs, bodywork in VehicleDefs.Body.cs.</summary>
    public static partial class VehicleDefs
    {
        public static readonly string[] Models = { "harrow_1500", "calder_sedan", "bulwark_6" };
        public static VehicleDef Create(string model)
        {
            var d = new VehicleDef { Model = model }; if (Array.IndexOf(Models, model) < 0) throw new ArgumentException("No vehicle called " + model);
            Chassis(d); Body(d); return d;
        }
    }
}
