# Judging the look

`shots.json` is a fixed list of pictures: the same places and moments in every build, so that a change can be seen instead of remembered. `render.py` takes them with the headless game and lays them out.

    python3 tools/looks/render.py --out /tmp/looks/now --runs land,storm
    python3 tools/looks/render.py --out /tmp/looks/now --against /tmp/looks/before

Score each picture from 1 to 5 on every line that applies. Nothing ships with a line under 3; the hero shots (`bluff_view`, `wheat_low`, `blacktop_chase`, `s1841_cone`, `s1842_close`, `n_backlit`, `p_figure`) need 4.

| Line | Question | Fails at once |
|---|---|---|
| Light | Warm low sun against steel-blue shade, shadow sides alive, highlights that roll off? | flat, grey, or clipped sky |
| Storm | One organised storm whose parts make sense together? Does the column turn with it? | smooth cone, visible steps or grain, a seam at the cloud base |
| Ground | Continuous from the lens to the horizon, no repeats, things stand in it, not on it? | tiling, floating objects, bare plastic |
| Construction | Could a person who builds or drives these say what it is and how old it is? | wrong thickness, impossible joints |
| Destruction | Does what is left explain what happened, piece by piece? | parts that vanish, clean edges |
| People | Would you know this person again? Weight on the feet, eyes that look? | plastic skin, clipping cloth, sliding |
| Steadiness | Anything crawling, popping, flickering between frames? | shimmer on wires and wheat |
| Reading | Can the player tell where the danger is and what to do, at arm's length on a phone? | storm hidden behind the interface |

Pictures made here come from a software renderer. They say nothing about speed or heat on a phone; those numbers only count when they were taken on one.
