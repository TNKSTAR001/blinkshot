using UnityEngine;

namespace PrairieStatic.Game.Actors
{
    /// <summary>One moving human: pose from clips, feet on the ground, everything laid over it. Owns no decisions; PersonCue says what the simulation knows.</summary>
    public sealed class Person
    {
        public readonly PersonRig Rig; public readonly PersonGait Gait; public readonly PersonFeet Feet; readonly PoseInertia _seam = new PoseInertia();
        public Person(PersonRig rig, ClipPack clips, PersonGround ground) { Rig = rig; Gait = new PersonGait(clips); Feet = new PersonFeet(ground); }

        public void Frame(in GaitWish wish, float dt)
        {
            Pose p = Rig.Pose; Gait.Play(wish, Rig, Feet, p, dt); if (Gait.Changed) _seam.Change(p, Gait.ChangeTime); _seam.Apply(p, dt);
            Rig.Forward(0, PoseBones.UpperLeg); Feet.Solve(Rig, wish.Place, wish.Heading, dt); Rig.Forward(PoseBones.Spine, PoseBones.UpperLeg); Rig.Twists(); Rig.Write();
        }
    }
}
