using System;
using System.Collections.Generic;

namespace PrairieStatic.Sim
{
    /// <summary>Scratch arrays for one evaluation, shared by all buildings of one simulation because they are evaluated one after another. Nothing here survives a call.</summary>
    internal sealed class StructureWorkspace
    {
        public readonly FrameSolver.Workspace Frame = new FrameSolver.Workspace(); public readonly RoomAir Air = new RoomAir();
        // per part. "Local" is the peak load on the part's own fasteners, "Frame" what acts at the same time over its neighbours too and is passed on.
        public Vec3[] OwnLocal = Array.Empty<Vec3>(), OwnFrame, PassLocal, PassFrame, TurnLocal, TurnFrame, Wind, Move, Turn; public float[] OutsideFrame, OutsideLocal, Speed;
        // per joint: force and moment handed from A to B, at the joint
        public Vec3[] Force = Array.Empty<Vec3>(), Moment; public float[] Demand, PullInternal;
        public bool[] Reach = Array.Empty<bool>(); public int[] Queue, Touched, Cluster; public readonly List<int> Members = new List<int>(64), Island = new List<int>(512), Picked = new List<int>(64);
        public readonly List<Vec2> Outline = new List<Vec2>(8); public int Stamp;

        public void Fit(StructureModel m)
        {
            Frame.Fit(m.Solver.Size); int n = m.PartCount, j = m.JointCount;
            if (OwnLocal.Length < n) { OwnLocal = new Vec3[n]; OwnFrame = new Vec3[n]; PassLocal = new Vec3[n]; PassFrame = new Vec3[n]; TurnLocal = new Vec3[n]; TurnFrame = new Vec3[n]; Wind = new Vec3[n]; Move = new Vec3[n]; Turn = new Vec3[n]; OutsideFrame = new float[n]; OutsideLocal = new float[n]; Speed = new float[n]; Reach = new bool[n]; Queue = new int[n]; Touched = new int[n]; Cluster = new int[n]; Stamp = 0; }
            if (Force.Length < j) { Force = new Vec3[j]; Moment = new Vec3[j]; Demand = new float[j]; PullInternal = new float[j]; }
        }
    }
}
