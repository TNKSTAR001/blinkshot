using System;
using System.Collections.Generic;
using System.Text;

namespace PrairieStatic.Sim
{
    /// <summary>
    /// Every sentence that is ever spoken on the radio, one entry per line: key, voice, text. The recording and synthesis pipeline reads this table; the key names the sound file.
    ///
    /// A bulletin with changing facts is put together from whole phrases that are each recorded once. Its VoiceKey is then the list of its parts joined with '+', to be played back to back
    /// (see Split). Numbers therefore appear only in fixed steps. Lines ending in .1, .2 … are alternatives for the same moment; the simulation picks one and avoids the last one used.
    ///
    /// Tone: people who do this every spring. Short sentences, facts first, names of roads and fields, no drama. Every organisation here is invented. Nothing is an imitation of a real alert.
    /// </summary>
    public static class RadioScript
    {
        /// <summary>Who speaks, and where on the dial.</summary>
        public enum Voice : byte { Desk, Net, Dispatch, Crew, Tow, Fire, Pell, Okafor, Lindqvist }
        public readonly struct Line { public readonly string Key, Text; public readonly Voice Voice; public Line(string key, Voice voice, string text) { Key = key; Voice = voice; Text = text; } }

        /// <summary>The name shown with a message. Mobile Six is the player, whoever they are playing.</summary>
        public static string Speaker(Voice v)
        {
            switch (v) { case Voice.Desk: return "Tolliver Weather Desk"; case Voice.Net: return "Skywarden Net"; case Voice.Dispatch: return "County Dispatch"; case Voice.Crew: return "Bridge crew"; case Voice.Tow: return "Tolliver Motor and Tow"; case Voice.Fire: return "Tolliver Fire"; case Voice.Pell: return "Pell"; case Voice.Okafor: return "Okafor"; default: return "Lindqvist"; }
        }
        public static RadioChannel Channel(Voice v) => v == Voice.Desk ? RadioChannel.WeatherRadio : v == Voice.Net ? RadioChannel.CoOpNet : v <= Voice.Fire ? RadioChannel.CountyDispatch : RadioChannel.ChaserNet;

        public static readonly IReadOnlyList<Line> Lines = new[]
        {
            // ---- Weather Desk: the bulletin that is on the air when the evening starts, and stays there until somebody gives them something newer.
            new Line("desk.previous", Voice.Desk, "Tolliver Weather Desk, repeating the 6:21 bulletin. A severe storm warning is in force for southern Calloway County until 7:00. The storm was twelve miles west-southwest of Tolliver, moving east at 25. Expect hail to the size of golf balls and gusts near 60."),
            new Line("desk.previous.short", Voice.Desk, "Repeating the 6:21 bulletin. Severe storm warning for southern Calloway County, until 7:00."),
            new Line("desk.quiet", Voice.Desk, "Tolliver Weather Desk. No watches and no warnings for Calloway County. The cap is strong and we expect it to hold. South wind near ten, clearing after dark."),
            new Line("desk.quiet.short", Voice.Desk, "Weather Desk. No warnings for Calloway County this evening."),
            // What the transmitter repeats between bulletins. It has its own battery and plays the last thing it was given, for as long as nobody gives it something else.
            new Line("desk.loop.severe", Voice.Desk, "Severe storm warning, Calloway County. Stay away from windows."),
            new Line("desk.loop.tornado", Voice.Desk, "Tornado warning, Calloway County. Basement, or the lowest inside room."),
            new Line("desk.loop.confirmed", Voice.Desk, "Tornado on the ground in Calloway County. Take cover now."),
            // Heads. All of them say that this is new.
            new Line("desk.new.1", Voice.Desk, "Tolliver Weather Desk. This is new information. It replaces the last bulletin."),
            new Line("desk.new.2", Voice.Desk, "Tolliver Weather Desk with a new warning. Disregard the one before it."),
            new Line("desk.new.3", Voice.Desk, "This is the Weather Desk in Tolliver. New warning, please listen."),
            new Line("desk.update.1", Voice.Desk, "Tolliver Weather Desk with an update."),
            new Line("desk.update.2", Voice.Desk, "Weather Desk again. The warning has been moved with the storm."),
            // What it is.
            new Line("desk.what.severe", Voice.Desk, "A severe storm warning is in force for Calloway County."),
            new Line("desk.what.tornado", Voice.Desk, "A tornado warning is in force for Calloway County."),
            new Line("desk.what.confirmed", Voice.Desk, "A tornado is on the ground in Calloway County. This is confirmed."),
            // Until when.
            new Line("desk.until.1900", Voice.Desk, "It runs until 7:00."),
            new Line("desk.until.1915", Voice.Desk, "It runs until 7:15."),
            new Line("desk.until.1930", Voice.Desk, "It runs until 7:30."),
            new Line("desk.until.1945", Voice.Desk, "It runs until 7:45."),
            new Line("desk.until.2000", Voice.Desk, "It runs until 8:00."),
            new Line("desk.until.2015", Voice.Desk, "It runs until 8:15."),
            // How we know.
            new Line("desk.basis.radar.1", Voice.Desk, "Radar shows tight rotation"),
            new Line("desk.basis.radar.2", Voice.Desk, "We have strong rotation on radar"),
            new Line("desk.basis.hail", Voice.Desk, "Radar shows a heavy hail core"),
            new Line("desk.basis.debris", Voice.Desk, "Radar is picking up debris in the air"),
            new Line("desk.basis.wallcloud", Voice.Desk, "A spotter reports a turning wall cloud"),
            new Line("desk.basis.funnel", Voice.Desk, "A spotter reports a funnel"),
            new Line("desk.basis.tornado.1", Voice.Desk, "A spotter has it in sight"),
            new Line("desk.basis.tornado.2", Voice.Desk, "A spotter reports it on the ground"),
            // Where.
            new Line("desk.area.coop_pulloff", Voice.Desk, "near the co-op elevator,"),
            new Line("desk.area.north_crossroads", Voice.Desk, "near Quarry Road and Section 31,"),
            new Line("desk.area.dahl_farm", Voice.Desk, "near the Dahl farm,"),
            new Line("desk.area.reyes_place", Voice.Desk, "near the Reyes place,"),
            new Line("desk.area.bridge_west", Voice.Desk, "at the County Road 14 bridge,"),
            new Line("desk.area.ford", Voice.Desk, "at the Quarry Road crossing,"),
            new Line("desk.area.relay", Voice.Desk, "at River Road and County Road 14,"),
            new Line("desk.area.bluff_overlook", Voice.Desk, "on the River Road bluffs,"),
            new Line("desk.area.tolliver", Voice.Desk, "at the edge of Tolliver,"),
            new Line("desk.area.west", Voice.Desk, "west of Section Road 31,"),
            new Line("desk.area.middle", Voice.Desk, "between Section Road 31 and the river,"),
            new Line("desk.area.east", Voice.Desk, "east of the river,"),
            // Which way, how fast.
            new Line("desk.toward.north", Voice.Desk, "moving north"),
            new Line("desk.toward.northeast", Voice.Desk, "moving northeast"),
            new Line("desk.toward.east", Voice.Desk, "moving east"),
            new Line("desk.toward.southeast", Voice.Desk, "moving southeast"),
            new Line("desk.toward.south", Voice.Desk, "moving south"),
            new Line("desk.toward.other", Voice.Desk, "with no clear direction,"),
            new Line("desk.speed.slow", Voice.Desk, "at a crawl."),
            new Line("desk.speed.15", Voice.Desk, "at about 15 miles an hour."),
            new Line("desk.speed.20", Voice.Desk, "at about 20 miles an hour."),
            new Line("desk.speed.25", Voice.Desk, "at about 25 miles an hour."),
            new Line("desk.speed.30", Voice.Desk, "at about 30 miles an hour."),
            new Line("desk.speed.35", Voice.Desk, "at about 35 miles an hour."),
            new Line("desk.speed.40", Voice.Desk, "at about 40 miles an hour."),
            new Line("desk.speed.50", Voice.Desk, "at 50 miles an hour or better."),
            // What to do.
            new Line("desk.do.severe", Voice.Desk, "Get vehicles under a roof and stay away from windows on the west side."),
            new Line("desk.do.tornado.1", Voice.Desk, "If you are in its path, go to a basement or an inside room on the lowest floor. Do not wait until you can see it."),
            new Line("desk.do.tornado.2", Voice.Desk, "Basement, or the lowest inside room you have. Take shoes and a light."),
            new Line("desk.do.confirmed.1", Voice.Desk, "Take cover now. If you are on the road, turn away from it. Do not race it."),
            new Line("desk.do.confirmed.2", Voice.Desk, "If you are in its path you have no time to look. Get down, get inside, cover your head."),
            new Line("desk.clear.1", Voice.Desk, "Tolliver Weather Desk. The warning for Calloway County is over. The storm has weakened. Stay away from wires on the ground."),
            new Line("desk.clear.2", Voice.Desk, "Tolliver Weather Desk. We have let the warning go. The worst of it has left the county. Check on your neighbors before you drive around to look."),
            new Line("desk.flood", Voice.Desk, "Tolliver Weather Desk. The Vesper is coming up. Water is over Quarry Road at the low crossing and there will be more of it. If you can't see the road, turn around."),

            // ---- Skywarden Net: the volunteers. Net control has sat at that microphone for nineteen seasons.
            new Line("net.open.1", Voice.Net, "Mobile Six, net control. Good copy on your check-in. You're the only one we have west of the river, so go easy out there."),
            new Line("net.open.2", Voice.Net, "Evening, Mobile Six. Net control. Everybody else is on the east side tonight, so what you see is what we've got."),
            new Line("net.open.quiet", Voice.Net, "Mobile Six, net control. Quiet one tonight. If you're out anyway, a clean reading from the north crossroads would help us check the instruments."),
            new Line("net.probe.ask.1", Voice.Net, "Six, if you can set a probe near Quarry and Section 31, the desk wants that pressure. Only if you like your way out."),
            new Line("net.probe.ask.2", Voice.Net, "Desk is asking for a probe at the north crossroads. Your call, Six. Leave yourself a road."),
            new Line("net.probe.up.1", Voice.Net, "We see your probe, Six. Numbers are coming in clean."),
            new Line("net.probe.up.2", Voice.Net, "Probe's on the board. Thank you, Six. Now get yourself some distance."),
            new Line("net.probe.fall.1", Voice.Net, "Six, your probe just started dropping. Something's close to it."),
            new Line("net.probe.fall.2", Voice.Net, "Pressure's falling at your probe. Falling fast."),
            new Line("net.probe.lost.1", Voice.Net, "We lost your probe. The last number's still up on the board."),
            new Line("net.probe.lost.2", Voice.Net, "Your probe went quiet, Six. We're keeping what it sent."),
            new Line("net.look.1", Voice.Net, "Six, the desk has rotation on the scope and nobody with eyes on it. What's under that base?"),
            new Line("net.look.2", Voice.Net, "Mobile Six, what do you see under it? Take your time and tell it straight."),
            new Line("net.copy.1", Voice.Net, "Copy, Six. Passing it to the desk."),
            new Line("net.copy.2", Voice.Net, "Good report. The desk has it."),
            new Line("net.copy.3", Voice.Net, "Got it, Six. I'm walking it over to them now."),
            new Line("net.copy.tornado.1", Voice.Net, "Copy, on the ground. That's going out right now. Six, do you have a road behind you?"),
            new Line("net.copy.tornado.2", Voice.Net, "On the ground, copy. Desk heard you. Keep your distance and keep talking."),
            new Line("net.copy.old.1", Voice.Net, "Six, we just got a report from you with an old time on it. We have it now, and it's on its way to the desk."),
            new Line("net.copy.old.2", Voice.Net, "There you are. Everything you sent is coming in at once. We have it, Six."),
            new Line("net.again.1", Voice.Net, "We already have that one, Six."),
            new Line("net.again.2", Voice.Net, "Same as your last, Six. Call when it changes."),
            new Line("net.doubt.1", Voice.Net, "Six, we can't make that one fit. Nobody else has it and the scope is clean there."),
            new Line("net.doubt.2", Voice.Net, "Desk doesn't see it, Six. No harm done. Look again when you can."),
            new Line("net.good.1", Voice.Net, "Six, that report checked out. The desk says thank you."),
            new Line("net.good.2", Voice.Net, "Your report lines up with what we're seeing. Nicely done, Six."),
            new Line("net.check.1", Voice.Net, "Loud and clear, Six."),
            new Line("net.check.2", Voice.Net, "Hear you fine, Mobile Six."),
            new Line("net.choice.1", Voice.Net, "Six, it's your call from here. Nobody's going to tell you where to stand."),
            new Line("net.choice.2", Voice.Net, "You've done the job already, Six. Whatever you do next, do it with a way out."),
            new Line("net.back.1", Voice.Net, "Net control is back on the air. Whoever got that generator going, thank you."),
            new Line("net.back.2", Voice.Net, "We're back. The relay's up and we can hear the west side again."),
            new Line("net.close.1", Voice.Net, "Mobile Six, net control. That's the night. Mind the wires going home."),
            new Line("net.close.2", Voice.Net, "Good work, Six. Go get something to eat. Net control is clear."),
            new Line("net.close.quiet", Voice.Net, "Mobile Six, that's a wrap on a quiet one. These count too. Net control is clear."),

            // ---- The county: roads, wires, people.
            new Line("dispatch.ford.closed", Voice.Dispatch, "County Dispatch. Quarry Road is closed at the low crossing, water's over it. The bridge on 14 is the only way across."),
            new Line("dispatch.ford.open", Voice.Dispatch, "County Dispatch. The Quarry Road crossing is out of the water. Take it slow, there's mud all over it."),
            new Line("dispatch.only", Voice.Dispatch, "County Dispatch. With the crossing under and the bridge shut, there is no way over the river right now."),
            new Line("crew.near.1", Voice.Crew, "Bridge crew. Gusts are getting up toward our limit. If you need to be on the other side, come now."),
            new Line("crew.near.2", Voice.Crew, "Bridge crew to anybody on 14. We'll hold it open as long as we can. That isn't long."),
            new Line("crew.shut.wind", Voice.Crew, "Bridge crew. We're over the wind limit. The bridge on 14 is closed."),
            new Line("crew.shut.river", Voice.Crew, "Bridge crew. River's at our mark. The bridge on 14 is closed until it drops."),
            new Line("crew.shut.tornado", Voice.Crew, "Bridge crew. We're pulling the barricade across and getting out of here. The bridge on 14 is closed."),
            new Line("crew.shut.other", Voice.Crew, "Bridge crew. The bridge on 14 is closed. Nobody crosses until it's been looked at."),
            new Line("crew.open", Voice.Crew, "Bridge crew. The bridge on 14 is open again. One at a time, please."),
            new Line("dispatch.dark.1", Voice.Dispatch, "County Dispatch. We're taking calls of lights out along 14 and up Section 31. Treat every wire as live."),
            new Line("dispatch.dark.2", Voice.Dispatch, "County Dispatch. Power is out west of the river. If you see a line down, stay in your vehicle and tell us where."),
            new Line("dispatch.dark.town", Voice.Dispatch, "County Dispatch. Power's out in Tolliver. We're on our own generator, so keep calling."),
            new Line("dispatch.lit.town", Voice.Dispatch, "County Dispatch. Lights are back on in Tolliver."),
            new Line("dispatch.lit", Voice.Dispatch, "County Dispatch. The line crew has Feeder 14 back up."),
            new Line("dispatch.smoke.1", Voice.Dispatch, "Tolliver Fire, County Dispatch. Smoke showing west of the river. Stand by for a location."),
            new Line("dispatch.smoke.2", Voice.Dispatch, "County Dispatch. We have a fire call. Tolliver Fire is getting dressed."),
            new Line("dispatch.trapped", Voice.Dispatch, "Tolliver Fire, County Dispatch. A house is down and we have people in it."),
            new Line("dispatch.hurt", Voice.Dispatch, "Tolliver Fire, County Dispatch. Someone's hurt out there. Bring the ambulance."),
            new Line("dispatch.damage", Voice.Dispatch, "County Dispatch. We have a report of a building damaged. Drivers, give it room."),
            new Line("dispatch.name.cr14", Voice.Dispatch, "County Dispatch. County Road 14"),
            new Line("dispatch.name.section31", Voice.Dispatch, "County Dispatch. Section Road 31"),
            new Line("dispatch.name.quarry", Voice.Dispatch, "County Dispatch. Quarry Road"),
            new Line("dispatch.name.river", Voice.Dispatch, "County Dispatch. River Road"),
            new Line("dispatch.name.dahl", Voice.Dispatch, "County Dispatch. Dahl Lane"),
            new Line("dispatch.why.debris", Voice.Dispatch, "is blocked by debris."),
            new Line("dispatch.why.wires", Voice.Dispatch, "has wires across it. Do not drive over them."),
            new Line("dispatch.why.mud", Voice.Dispatch, "is too soft to drive."),
            new Line("dispatch.why.fire", Voice.Dispatch, "is closed for smoke and fire."),
            new Line("dispatch.why.open", Voice.Dispatch, "is open again."),
            new Line("fire.rolling", Voice.Fire, "Tolliver Fire is rolling."),
            new Line("fire.stuck", Voice.Fire, "Tolliver Fire. We can't get over the river. We'll go the minute somebody opens a road."),
            new Line("fire.around", Voice.Fire, "Tolliver Fire. That road's blocked. We're going around."),
            new Line("fire.out.1", Voice.Fire, "Tolliver Fire to Dispatch. We have them out. Everybody's talking."),
            new Line("fire.out.2", Voice.Fire, "Tolliver Fire. They're out and they're asking for coffee."),
            new Line("tow.coming", Voice.Tow, "Tolliver Motor and Tow. We heard. Stay with the truck, we'll pull you out."),
            new Line("tow.loaner", Voice.Tow, "Motor and Tow. That truck's done for tonight. We're bringing you a loaner. It's a sedan, so be kind to it."),
            new Line("tow.done", Voice.Tow, "Motor and Tow. You're back on the road. Try to stay on it."),
            new Line("tow.wait", Voice.Tow, "Motor and Tow. Not while that's on top of you. We'll come when it's moved off."),

            // ---- The other chasers, on simplex. Pell measures, Okafor enjoys himself, Lindqvist says as little as possible.
            new Line("chaser.early.1", Voice.Pell, "South wind has some shoulder to it. The wheat's laying over in strips."),
            new Line("chaser.early.2", Voice.Okafor, "Anvil's all the way over us and I can still smell the diner. This is the good part."),
            new Line("chaser.early.3", Voice.Lindqvist, "No rain on me. Base is high and flat."),
            new Line("chaser.early.4", Voice.Pell, "Inflow's warm and it's not letting up. That storm is well fed."),
            new Line("chaser.base.1", Voice.Pell, "Something's coming down under the southwest side of the base. Slowly."),
            new Line("chaser.base.2", Voice.Okafor, "There's daylight under the whole thing except that one spot. Watch that spot."),
            new Line("chaser.wall.1", Voice.Lindqvist, "Wall cloud. Lower on the rain side. It's turning."),
            new Line("chaser.wall.2", Voice.Pell, "That lowering is going around. Pick a point on it and count to thirty."),
            new Line("chaser.slot.1", Voice.Okafor, "Bright notch cutting in behind it. That's the dry air wrapping. It'll do something soon or it won't do anything."),
            new Line("chaser.slot.2", Voice.Pell, "The clear slot's halfway around. If it's going to, it's going to now."),
            new Line("chaser.gap.1", Voice.Lindqvist, "Nothing hanging down. But the dust is going in a circle."),
            new Line("chaser.gap.2", Voice.Pell, "Don't let the gap fool you. That dust is the tornado."),
            new Line("chaser.down.1", Voice.Okafor, "It's on the ground. It's on the ground. Give it room."),
            new Line("chaser.down.2", Voice.Pell, "Tornado, on the ground. I'm staying where I am."),
            new Line("chaser.down.3", Voice.Lindqvist, "It's down."),
            new Line("chaser.strong.1", Voice.Pell, "It's tightening up. If you're east of it, stop being east of it."),
            new Line("chaser.strong.2", Voice.Okafor, "Listen to that. I'm a mile off with the windows up and I can hear it."),
            new Line("chaser.many.1", Voice.Lindqvist, "There's more than one. They're going around each other."),
            new Line("chaser.thin.1", Voice.Okafor, "It's roping out. Careful. They still hit when they're thin."),
            new Line("chaser.up.1", Voice.Pell, "It's up. Don't relax. Look east of where it was."),
            new Line("chaser.up.2", Voice.Lindqvist, "Gone. Dust's still falling."),
            new Line("chaser.bust.1", Voice.Okafor, "And there it goes. All dressed up and it fell apart."),
            new Line("chaser.bust.2", Voice.Lindqvist, "Rotation's gone. Cold air got under it."),
            new Line("chaser.hail.1", Voice.Lindqvist, "Hail's loud north of the base. Stay out from under that."),
            new Line("chaser.hail.2", Voice.Okafor, "I just heard somebody's windshield go. I think it was mine."),
            new Line("chaser.wire.1", Voice.Okafor, "Green flash, down low. That's a power line, not lightning."),
            new Line("chaser.dark.1", Voice.Lindqvist, "The elevator just went dark. Whole west side's dark."),
            new Line("chaser.dead.1", Voice.Pell, "The relay's off the air, Six. Nobody in Tolliver heard any of that."),
            new Line("chaser.dead.2", Voice.Okafor, "They're still running the old warning over there. They don't know about this one."),
            new Line("chaser.near.1", Voice.Pell, "Six, that's closer to you than it looks. Know your road out."),
            new Line("chaser.near.2", Voice.Lindqvist, "Six. Move."),
            new Line("chaser.quiet.1", Voice.Okafor, "Well. I've got a sandwich and a sunset. I'm calling it a win."),
            new Line("chaser.quiet.2", Voice.Pell, "The cap held. It was always going to hold."),
            new Line("chaser.quiet.3", Voice.Lindqvist, "One tower. It gave up."),
            new Line("chaser.quiet.4", Voice.Okafor, "You can hear the elevator hum from out here. When do you ever get to hear that."),
            new Line("chaser.late.1", Voice.Okafor, "I'm heading for the diner. Whoever's last buys the pie."),
            new Line("chaser.late.2", Voice.Pell, "I have eleven minutes of it on tape. I'm going to watch it eleven times."),
        };

        static readonly Dictionary<string, int> Index = MakeIndex();
        static Dictionary<string, int> MakeIndex() { var d = new Dictionary<string, int>(Lines.Count, StringComparer.Ordinal); for (int i = 0; i < Lines.Count; i++) d.Add(Lines[i].Key, i); return d; }

        public static bool TryGet(string key, out Line line) { if (key != null && Index.TryGetValue(key, out int i)) { line = Lines[i]; return true; } line = default; return false; }
        public static bool Has(string key) => key != null && Index.ContainsKey(key);
        /// <summary>The recordings a VoiceKey stands for, in the order they are played.</summary>
        public static string[] Split(string voiceKey) => string.IsNullOrEmpty(voiceKey) ? Array.Empty<string>() : voiceKey.Split('+');
        /// <summary>The words of a VoiceKey, whole or put together. Null when a part does not exist.</summary>
        public static string Text(string voiceKey)
        {
            if (TryGet(voiceKey, out Line one)) return one.Text; string[] parts = Split(voiceKey); if (parts.Length == 0) return null; var sb = new StringBuilder(160);
            for (int i = 0; i < parts.Length; i++) { if (!TryGet(parts[i], out Line l)) return null; if (i > 0) sb.Append(' '); sb.Append(l.Text); } return sb.ToString();
        }
        /// <summary>How many alternatives a moment has: "net.copy" has net.copy.1 to net.copy.3. 0 when the key stands alone.</summary>
        public static int Alternatives(string group) { int n = 0; while (Index.ContainsKey(group + "." + (char)('1' + n)) && n < 9) n++; return n; }

        /// <summary>
        /// Seconds the words take: about 165 words a minute over a radio, a breath between sentences and the click at each end. The simulation needs it to keep people from talking over each other;
        /// it cannot depend on the length of a sound file, which differs between builds.
        /// </summary>
        public static float Seconds(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f; int words = 1, stops = 0; for (int i = 0; i < text.Length; i++) { char c = text[i]; if (c == ' ') words++; else if ((c == '.' || c == '?' || c == ',') && (i + 1 == text.Length || text[i + 1] == ' ')) stops += c == ',' ? 1 : 2; else if (c >= '0' && c <= '9') { if (i + 1 < text.Length && text[i + 1] >= '0' && text[i + 1] <= '9') words++; } }
            return 0.5f + words / 2.75f + stops * 0.16f;
        }
    }
}
