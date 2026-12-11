// The power trees for every power after Regeneration and Elastic (those two are written out in HumanPowers).
// Each tree has the same shape: the power at the bottom, two branches of three going up with a side branch of two
// off each, and the last upgrade on top needing the top of both branches. Ids: the power's id for the base, then
// id.a1 to a3 (left branch), id.as1, as2 (its side branch), id.b1 to b3, id.bs1, bs2 (right) and id.cap (the top).
using UnityEngine;

public static class HumanPowerTrees
{
    public static void AddAll(HumanPowers p)
    {
        p.Define("density", "Density", new Color(0.6f, 0.65f, 0.75f), "Turn heavy as iron or light as a feather. Crush through anything, or float and get flung.", "E heavy   Z light   F punch", new[] {
            "Density", "E goes heavy (3x your weight), Z goes light (half). Press the same key again to go back to normal. Changing takes half a second and only works on the ground. Heavy, you scrape along the ground in a shower of sparks, more with every Iron level. Heavy, you're hard as iron too (harder with every Iron level): fast enough, you smash through walls and dig craters where you land.",
            "Iron I", "Heavy is now 5x your weight, and heavy punches hit twice as hard. Heavy punches knock people back further with every Iron level, and from Iron I they knock them down.",
            "Iron II", "While heavy nothing knocks you over, and hard landings don't hurt.",
            "Iron III", "While heavy, bullets flatten on your skin and drop off, and your punches send people flying.",
            "Crush I", "Land on someone while heavy and you crush them: a hard blunt hit, bones break, they go down.",
            "Crush II", "A heavy landing sends out a shockwave that knocks people over and shoves loose things away.",
            "Feather I", "While light you fall slowly, jump twice as high and landings never hurt. Hold Space in the air to glide (slowly).",
            "Feather II", "Glide much faster, but it wobbles and steers loosely.",
            "Feather III", "Glide like a skydiver: fast and steady. Look down to dive and pick up speed, look up to climb.",
            "Switch I", "Changing is instant and works mid-air.",
            "Switch II", "Go light, jump, and press E at the top: you drop like a meteor and hit the ground with a double-strength shockwave.",
            "Neutron Star", "X: for 6 seconds you're so dense everything loose within 8 m falls towards you and smashes into you. 15 s cooldown."
        });
        p.Define("bones", "Bone Blades", new Color(0.93f, 0.9f, 0.78f), "Grow bone spikes and swords out of your arms and back.", "E blades out/in   F slash   Z porcupine (Spines II)   X extra arms (10 s)", new[] {
            "Bone Blades", "E grows a bone blade out of your right forearm (E again pulls it in). With it out, F slashes: deep cuts that bleed. Blades chip as they hit things and break after a while, then regrow in 10 s.",
            "Blades I", "A blade on both arms. F slashes with each in turn.",
            "Blades II", "Longer, sharper blades: a slash cuts limbs clean off.",
            "Blades III", "Serrated blades saw through bone: they cut harder, and anything they don't cut off, they break.",
            "Spines I", "A row of spines grows down your back, with horns on your shoulders. Anyone pressed up against you gets cut.",
            "Spines II", "Bigger spines and two more rows. Z: porcupine, bone spikes burst out all over your body and all fly off at once in every direction. Rests 10 s.",
            "Plating I", "Flat bone plates like the Armored Titan's: your pecs, your six-pack and your shoulder blades. Your sides and everything else stay open. A hit on a plate does half damage and chips it; a hit in a gap hurts as normal. A plate that takes enough breaks off and grows back in 6 s. A blade can't cut a limb off through a plate.",
            "Plating II", "Shoulder caps, forearm plates, thigh plates and shin guards over the knees, thicker and greyer: hits on plates do 40%, and bullets sometimes glance off.",
            "Plating III", "A brow plate and a jaw plate (the eyes stay open), the backs of your hands and the tops of your feet, the thickest plates: hits on plates do 30%, and bullets often glance off.",
            "Marrow I", "Broken blades regrow in 2 s instead of 10, broken plates in 3 s instead of 6.",
            "Marrow II", "Your blades never break, and broken plates grow back in 1.5 s.",
            "Ossuary", "X: two skeletal arms grow out of your upper back, held up like a mantis's, and stab at anything that comes close, by themselves, for 10 s (X again pulls them in early). Rests 15 s."
        });
        p.Define("ooze", "Ooze", new Color(0.45f, 0.85f, 0.35f), "Your body turns liquid. Bullets pass through, you squeeze through gaps and reform.", "E turn liquid   Z seep (Seep II)   V splash apart (Splash)   F fling (Engulf)   X wave", new[] {
            "Ooze", "E: turn liquid for 2 seconds: slime from the waist down, sliding on a blob (WASD, Shift faster, Space hops). Bullets pass straight through you, falls don't hurt and blows barely do. Nothing kills you until 30% of you is gone, then you melt into the floor (losing your head doesn't, but going solid without one does). Wounds heal, and anything cut off melts away as goo while half of it grows back. E again to turn solid early.",
            "Fluid I", "Stay liquid for 4 seconds.",
            "Fluid II", "8 seconds.",
            "Fluid III", "Stay liquid as long as you like.",
            "Seep I", "No effect for now (it let you flow through crates, and crates are gone).",
            "Seep II", "While liquid, Z: you sink down into the floor, travel under it as a line of bubbling slime, and well back up out of a puddle where you're aiming, up to 15 m away. Nothing can touch you on the way.",
            "Engulf I", "While liquid, touching someone wraps your slime round their nearest limb: you hold it and drag them along wherever you slide. F flings them where you aim.",
            "Engulf II", "You go for their head instead, a ball of slime round it: they can't breathe while you hold on.",
            "Engulf III", "What you engulf dissolves: the flesh inside your slime melts into slime that flows up into you and heals you, and makes what you lost grow back faster. Dissolving a head (dead or alive, even a loose one) grows your lost limbs back whole.",
            "Splash I", "V: burst into globs of slime that fly out and land, wobbling. V again (or after 2.5 s) they flow back together where you split and you rise out of them. Nothing can touch you while you're apart.",
            "Splash II", "One more glob, and they flow together into the one nearest where you're aiming.",
            "Primordial Soup", "X: become a breaking wave of slime that surges where you aim, sweeping people and loose things up and along with it, until it crashes (after 2.5 s or into a wall) in a great splash and you rise out of it. 12 s cooldown."
        });
        p.Define("giant", "Giant", new Color(0.95f, 0.6f, 0.3f), "Grow huge or shrink tiny.", "E grow   Z shrink   F punch   X smallest/biggest (Size Shift)", new[] {
            "Giant", "E: grow to 1.5x your size. Z goes back down. Bigger means heavier, slower (huge lumbering strides), harder to hurt, far stronger: hold a mouse button on something to lift and throw it (F), rip lumps out of walls, punch holes in them, and smash the arena just by falling on it.",
            "Grow I", "E grows you to 2x.",
            "Grow II", "3x.",
            "Grow III", "5x.",
            "Stomp I", "Big, every step sends out a shockwave that knocks people and loose things near your feet over and away.",
            "Stomp II", "Step on someone and you crush them.",
            "Shrink I", "Z shrinks you to half size.",
            "Shrink II", "Quarter size: very hard to hit.",
            "Shrink III", "Tiny, an eighth of your size.",
            "Micro Punch I", "Shrunk, your punches still hit at full strength.",
            "Micro Punch II", "Shrunk, your tiny punch hits with enormous knockback: people and loose things go flying.",
            "Size Shift", "Every size change is instant, and X jumps straight between your smallest and biggest."
        });
        p.Define("swarm", "Swarm", new Color(0.75f, 0.7f, 0.5f), "Your body splits into a cloud of small pieces that put themselves back together.", "E burst into a cloud   Z send a swarm (Split)   X hive (F jump-punch)", new[] {
            "Swarm", "E: your body bursts into a cloud of chunks of yourself, big and small (insides and all), with your blood floating among them for 2 seconds, then everything spins up into a little tornado and builds you back up, feet first. Steer the cloud with WASD, Space up, Ctrl down.",
            "Scatter I", "Nothing can hit the cloud, and it lasts 4 seconds.",
            "Scatter II", "The cloud moves twice as fast.",
            "Scatter III", "Stay a cloud as long as you like (E to reform).",
            "Sting I", "The cloud cuts whoever it passes through.",
            "Sting II", "The cloud strips flesh away.",
            "Split I", "Z sends a piece of your arm off as a swarm of chunks to where you aim: 6 shots, your hands first (small swarms), then your forearms, then your upper arms (the biggest, hardest stinging). Each whirls round whoever is there, stinging, then streams home and builds itself back onto you.",
            "Split II", "Your swarms stay out 6 seconds instead of 4, and one aimed near someone finds them.",
            "Split III", "Every piece bites: swarms do twice the damage.",
            "Rebuild I", "When you reform, lost limbs come back.",
            "Rebuild II", "What the cloud strips off other people heals you.",
            "Hive", "X: split into ten tiny faceless copies of yourself until you press X again. You are one of them (WASD, Space jump, F jump-punch). The other nine hunt on their own, each its own way: one circles and strikes when it feels like it, one charges straight in, one zigzags, one hops about and leaps in, one sneaks round behind, one tackles legs, one pounces from afar, one fakes before it strikes, one waits until they're down or busy. Whoever you go for, they all go for. They find their way round walls and hop out of craters. Each punch is a man's punch. A bullet or a blast pops one. 20 s cooldown after."
        });
        p.Define("speed", "Speed", new Color(1.0f, 0.85f, 0.25f), "Run absurdly fast while everything else looks slow.", "Shift sprint   Space at a wall: run up it   F punch (flurry while sprinting)   E whirlwind (Wall Run II)   X lightspeed", new[] {
            "Speed", "Sprinting is 2x as fast, with a faint trail of afterimages.",
            "Speed I", "3x, and more afterimages.",
            "Speed II", "5x, and a longer, hotter trail that smears out behind you.",
            "Speed III", "10x, and a long blazing trail of afterimages, white hot to red.",
            "Wall Run I", "Sprint into a wall and you run straight up it. With Reflexes, jump just before the wall.",
            "Wall Run II", "E: run circles round where you stand and whip up a whirlwind that throws things about.",
            "Reflex I", "Sprinting, you dodge round things just in front of you and brake for walls.",
            "Reflex II", "You see things further off and turn early, then go back to the line you were running on.",
            "Reflex III", "You see far ahead and weave through everything, back onto your line each time. A wall in the way, you run along it until you stop sprinting. Jump just before a wall to run up it (Wall Run I).",
            "Blur Punch I", "F while sprinting: a flurry of 10 punches in a blink.",
            "Blur Punch II", "Your running speed goes into your punches.",
            "Lightspeed", "X: cross to where you aim (up to 40 m) instantly. 0.75 s later a sonic boom goes off all along the way you went. 6 s cooldown."
        });
        p.Define("blink", "Blink", new Color(0.6f, 0.45f, 1.0f), "Teleport a short distance in an instant.", "E blink   Z blink behind (Behind You)   V blink them away (Behind You III)   X everywhere", new[] {
            "Blink", "E: teleport up to 5 m to where you're looking. One charge, back in 1.5 s.",
            "Range I", "10 m.",
            "Range II", "20 m.",
            "Range III", "Anywhere you can see, up to 60 m.",
            "Chain I", "Two charges: blink twice in a row.",
            "Chain II", "Four charges.",
            "Behind You I", "Z: blink straight behind whoever (or whatever) you're aiming at.",
            "Behind You II", "Whoever you're holding comes with you.",
            "Behind You III", "V: blink the person or thing you aim at 10 m up into the air instead of you.",
            "Displace I", "Arriving pushes everything around you away.",
            "Displace II", "Blink right into someone and the part of them you land in bursts apart.",
            "Everywhere", "X: aim at someone and you blink round them six times, hitting from every side, and end up behind them. 8 s cooldown."
        });
        p.Define("flight", "Flight", new Color(0.55f, 0.8f, 1.0f), "Fly freely through the air.", "Space twice fly   Space/Ctrl up/down   Z dive   E flap   X skyfall", new[] {
            "Flight", "Press Space again in the air to fly for 3 seconds: steer with WASD, Space up, Ctrl down. Space twice again to stop. It recharges on the ground.",
            "Flight I", "Fly for 10 seconds.",
            "Flight II", "Fly as long as you like.",
            "Flight III", "Hold Shift while flying for a supersonic boost, with a boom.",
            "Dive I", "Z while flying: dive-bomb where you aim, slamming into whoever is there.",
            "Dive II", "Your dive lands with a crater blast that throws everything back.",
            "Lift I", "You can fly carrying a person (grab them with your hands).",
            "Lift II", "Carry heavy things too.",
            "Lift III", "Carry two at once, one in each hand, at full speed.",
            "Wings I", "E: flap to blast everything in front of you back.",
            "Wings II", "Your flap whips up a whirlwind where you aim.",
            "Skyfall", "X: grab whoever you're aiming at (within 4 m), rocket up out of sight with them, and spike them into the ground. 10 s cooldown."
        });
        p.Define("crawler", "Wall Crawler", new Color(0.45f, 0.75f, 0.4f), "Stick to any surface and run along walls and ceilings.", "walk into a wall to climb   Space leap off   Z pounce   E strand   V web   X apex", new[] {
            "Wall Crawler", "Walk into a wall or pillar to stick to it and climb: W up, S down, A/D sideways. Space jumps off.",
            "Cling I", "Stick to any surface, however steep or overhanging, and climb over the top of walls and pillars.",
            "Cling II", "Climb at full running speed.",
            "Cling III", "Space leaps from a wall where you aim and you stick to the next thing you hit. Falls never hurt.",
            "Pounce I", "Z while on a wall: leap onto whoever you aim at and knock them flat.",
            "Pounce II", "You pin them to the ground for 3 seconds.",
            "Sticky I", "Your grabs can't be escaped or broken.",
            "Sticky II", "E shoots a sticky strand where you aim: whoever (or whatever) it hits is stuck where they are for 6 seconds.",
            "Sticky III", "V shoots a sticky blob that covers the area where it lands: anything in it gets stuck.",
            "Swing I", "Strand a wall and keep holding E: you swing from it. Let go to fling yourself.",
            "Swing II", "Strand someone and keep holding E: you yank them towards you.",
            "Apex Predator", "X: drop on whoever you aim at (up to 15 m), grab them and drag them back up to where you were. 10 s cooldown."
        });
        p.Define("portals", "Portals", new Color(0.3f, 0.75f, 1.0f), "Place two portals that people and objects pass through.", "E entry portal   Z exit portal   V close (Slice)   B next pair (Reach III)   X loop", new[] {
            "Portals", "E places the entry portal where you aim, Z the exit (up to 10 m, on the ground). Anything that goes into one comes out of the other. Placing takes half a second.",
            "Reach I", "Up to 25 m.",
            "Reach II", "Anywhere you can see, on any surface.",
            "Reach III", "Three pairs at once. B picks which pair you're placing.",
            "Quick Cast I", "Portals open instantly.",
            "Quick Cast II", "You can place them mid-air while falling.",
            "Momentum I", "You keep your speed through portals.",
            "Momentum II", "Things are launched out of the exit.",
            "Momentum III", "Aim the entry at someone and it opens under their feet.",
            "Slice I", "V closes your portals: anyone half way through is cut in two where the portal was.",
            "Slice II", "Aim a portal at someone's limb: it opens on them, and closing it slices the limb off.",
            "Loop", "X: a portal at your feet and one above it: you fall round the loop, faster and faster. X again launches you where you aim."
        });
        p.Define("tk", "Telekinesis", new Color(0.85f, 0.45f, 1.0f), "Grab and throw anything with your mind, people included.", "E grab what you aim at   F throw   Z drop / shield   V twist (Grip II)   X maelstrom", new[] {
            "Telekinesis", "E lifts what you're aiming at (up to 20 m) and holds it floating in front of you: small things like limbs and loose chunks. F throws it where you aim, Z drops it.",
            "Lift I", "Lift bigger loose things, like chunks of rock.",
            "Lift II", "Lift people.",
            "Lift III", "Several things at once: E again grabs another, up to four.",
            "Throw I", "Throws hit hard.",
            "Throw II", "Throw at bullet speed.",
            "Grip I", "Aim at someone's limb and E holds just that limb.",
            "Grip II", "Hold V to twist the limb you're holding until it breaks.",
            "Grip III", "Keep twisting and it comes off.",
            "Shield I", "Z holds what you're carrying in front of you as a shield (Z again: drop).",
            "Shield II", "Bullets coming at you stop in mid-air in front of you. F throws them back.",
            "Maelstrom", "X: for 8 seconds everything loose nearby orbits round you. F flings the lot outwards. 15 s cooldown."
        });
        p.Define("gravity", "Gravity", new Color(0.5f, 0.4f, 0.9f), "Change which way gravity pulls, for yourself, an area or one person.", "E your gravity (hold: fall where you aim)   Ctrl in the air slam   Z pull   V crush   X zero G", new[] {
            "Gravity", "E flips your gravity: you fall up to the top of the arena walls (there's an invisible ceiling) and lie there. E again to fall back down.",
            "Shift I", "Aim at a wall or pillar and E makes you fall towards it instead.",
            "Shift II", "E cycles normal, flipped, then floating with no gravity at all (WASD drifts you).",
            "Shift III", "Hold E to fall in whatever direction you're aiming: you fly. Let go and normal gravity comes back.",
            "Weight I", "Hold Ctrl in the air for double gravity, and heavy landings don't hurt.",
            "Weight II", "Ctrl in the air slams you into the ground: a ground pound shockwave.",
            "Pull I", "Z flips gravity for the object you aim at for 5 seconds: it falls up.",
            "Pull II", "Works on people: they fall upwards.",
            "Pull III", "Z flips gravity for everything within 4 m of where you aim.",
            "Crush I", "V: heavy gravity pins the person you aim at to the floor for 4 seconds.",
            "Crush II", "So heavy their bones start breaking.",
            "Zero G", "X: for 6 seconds gravity switches off for everything but you. 15 s cooldown."
        });
        p.Define("shock", "Shockwave", new Color(0.95f, 0.95f, 0.95f), "Stomp or clap to blast everything around you away.", "E clap   Z stomp   F punch   X sonic boom", new[] {
            "Shockwave", "E: clap to blast a cone in front of you, 3 m, shoving everything back.",
            "Blast I", "A bigger blast, 4.5 m, harder.",
            "Blast II", "Knocks people over.",
            "Blast III", "Breaks bones.",
            "Range I", "A wider cone.",
            "Range II", "A full ring all round you.",
            "Stomp I", "Z: stomp to send a wave along the ground that knocks people's legs out.",
            "Stomp II", "The floor ripples: a bigger, harder wave.",
            "Stomp III", "The wave launches everything it passes into the air.",
            "Echo I", "A second wave follows each one.",
            "Echo II", "Three waves.",
            "Sonic Boom", "X: one wave so strong it bursts skin, 10 m all round. 12 s cooldown."
        });
        p.Define("field", "Force Field", new Color(0.35f, 0.85f, 1.0f), "A bubble around you that blocks and reflects.", "E bubble   Z burst (Reflect III)   V wall / bubble someone   X crusher", new[] {
            "Force Field", "E: a bubble round you that blocks bullets for 2 seconds. 4 s cooldown.",
            "Hold I", "5 seconds.",
            "Hold II", "10 seconds.",
            "Hold III", "It lasts as long as you stand still.",
            "Size I", "A bigger bubble.",
            "Size II", "V on someone puts a bubble round them instead.",
            "Reflect I", "Bullets bounce back the way they came.",
            "Reflect II", "Anything that hits the bubble is thrown back hard.",
            "Reflect III", "Z bursts the bubble outwards as a blast.",
            "Shape I", "V (not aiming at anyone): a flat wall in front of you instead, for 8 seconds.",
            "Shape II", "A bubble you put on someone traps them: they can't get out.",
            "Crusher", "X: trap whoever you aim at in a bubble and shrink it until they burst. 12 s cooldown."
        });
        p.Define("pyro", "Pyro", new Color(1.0f, 0.45f, 0.15f), "Fire. Set things alight and burn skin to char.", "E fireball   Z flamethrower (Flame I)   V nova (Fireproof III)   F punch", new[] {
            "Pyro", "E throws a fireball: what it hits catches fire and burns for a few seconds, reddening and blistering skin.",
            "Flame I", "Hold Z for a flamethrower.",
            "Flame II", "Hotter: burning skin chars black.",
            "Flame III", "White hot: fire cooks down through the muscle.",
            "Spread I", "Fireballs set the floor burning where they land.",
            "Spread II", "They leave big burning puddles that last.",
            "Fireproof I", "Fire can't hurt you.",
            "Fireproof II", "Your body burns: your punches set people alight.",
            "Fireproof III", "V: Nova, explode in flames all round you and walk away. 10 s cooldown.",
            "Cauterise I", "When you're on fire your wounds stop bleeding.",
            "Cauterise II", "Fire heals you a little.",
            "Phoenix", "When you die you burst into flames and come back on the spot. Once a minute."
        });
        p.Define("cryo", "Cryo", new Color(0.6f, 0.9f, 1.0f), "Ice. Freeze anything solid, and frozen limbs shatter like glass.", "E freezing blast (hold: ice spear)   Z icy floor   V ice wall   X absolute zero", new[] {
            "Cryo", "E: a freezing blast in front of you. Frost slows people down.",
            "Frost I", "More frost: limbs stiffen up.",
            "Frost II", "Limbs freeze solid and stay where they are.",
            "Frost III", "Enough frozen limbs and the whole body freezes: a statue that topples over.",
            "Shatter I", "Hit a frozen limb hard enough and it snaps off.",
            "Shatter II", "Hit a frozen body hard and it bursts into ice shards.",
            "Ice I", "Z: make the floor where you aim slippery. People fall over on it.",
            "Ice II", "V: raise an ice wall where you aim.",
            "Ice III", "Ice armour over yourself: half damage, cold can't touch you.",
            "Spikes I", "Your icy floor bursts into spikes that cut whoever stands there.",
            "Spikes II", "Hold E and let go to throw an ice spear: it impales and freezes.",
            "Absolute Zero", "X: freeze everything round you at once, 8 m. 15 s cooldown."
        });
        p.Define("electro", "Electro", new Color(0.55f, 0.7f, 1.0f), "Lightning. Shocks make bodies twitch and seize up.", "E bolt   Z charge up (Charge II)   V lightning travel (Charge III)   X thunderstorm", new[] {
            "Electro", "E: a short bolt (6 m) that makes whoever it hits twitch.",
            "Shock I", "Longer bolts, 12 m.",
            "Shock II", "The bolt seizes them up for 2 seconds.",
            "Shock III", "It knocks them out cold.",
            "Chain I", "The bolt jumps to a second person nearby.",
            "Chain II", "It jumps on to anyone near them, up to five jumps.",
            "Charge I", "Your punches shock.",
            "Charge II", "Z charges you up: you run 1.7x faster while charged.",
            "Charge III", "V: turn into lightning and strike where you aim (up to 25 m), shocking everyone along the way.",
            "Static I", "A field round you shocks anyone who comes close.",
            "Static II", "The field fries bullets coming at you.",
            "Thunderstorm", "X: for 8 seconds lightning rains down on the arena, on people. 20 s cooldown."
        });
        p.Define("acid", "Acid", new Color(0.6f, 1.0f, 0.2f), "Melts flesh layer by layer: skin, then muscle, then bone.", "E spit   Z fumes   F punch   X dissolve", new[] {
            "Acid", "E: spit acid. Where it lands on someone it eats into the skin for a few seconds.",
            "Corrode I", "It melts into the muscle.",
            "Corrode II", "It melts bone.",
            "Corrode III", "It melts through anything.",
            "Pool I", "Spit leaves acid puddles that eat at the feet of anyone standing in them.",
            "Pool II", "Puddles spread wider and eat feet away.",
            "Acid Blood I", "Your blood burns: anyone close to you while you bleed gets splashed.",
            "Acid Blood II", "Anything you grab burns.",
            "Acid Blood III", "Your punches melt through limbs.",
            "Fumes I", "Z: breathe out an acid cloud. People in it choke.",
            "Fumes II", "The cloud melts skin.",
            "Dissolve", "X: touch someone (within 3 m) and they melt into a puddle. 15 s cooldown."
        });
        p.Define("earth", "Earth", new Color(0.65f, 0.5f, 0.35f), "Raise pillars, walls and boulders out of the ground.", "E pillar   V wall (Raise II)   Z boulder   B quake   X tectonic", new[] {
            "Earth", "E raises a stone pillar out of the floor where you aim. It sinks back after 10 seconds.",
            "Raise I", "Pillars shoot up fast enough to launch whoever is on them.",
            "Raise II", "V raises a wall across where you aim.",
            "Raise III", "V raises a ring of walls round you.",
            "Boulder I", "Z tears up a boulder and throws it where you aim.",
            "Boulder II", "Boulders shatter into shrapnel when they hit.",
            "Quake I", "B: a tremor knocks everyone near you over.",
            "Quake II", "The floor cracks: a bigger tremor that keeps people stumbling.",
            "Quake III", "The ground swallows people: they sink in up to their waist and are stuck for a few seconds.",
            "Stone Skin I", "Rock armour: half damage, and you're heavier.",
            "Stone Skin II", "Sprint and press Ctrl to curl up and roll as a boulder, flattening people.",
            "Tectonic", "X: the floor round you heaves up and down in big slabs for 6 seconds. 15 s cooldown."
        });
        p.Define("water", "Water", new Color(0.3f, 0.55f, 1.0f), "Water jets and waves that knock people over and wash blood away.", "hold E jet   Z head bubble   V wave   B whirlpool   X deep pressure", new[] {
            "Water", "Hold E: a water jet that pushes people and things.",
            "Pressure I", "A stronger jet.",
            "Pressure II", "The jet cuts skin.",
            "Pressure III", "A water blade: it cuts limbs off.",
            "Bubble I", "Z: trap the head of whoever you aim at in a water bubble for 4 seconds: they can't breathe.",
            "Bubble II", "10 seconds.",
            "Wave I", "V: a wave that rolls out in front of you and knocks people over.",
            "Wave II", "V also floods the floor round you: people wade slowly.",
            "Wave III", "A tidal wave right across the arena.",
            "Whirlpool I", "B: a whirlpool where you aim that drags things in.",
            "Whirlpool II", "Stronger, and whoever reaches the middle can't get out.",
            "Deep Pressure", "X: trap whoever you aim at in a ball of water and crush them. 12 s cooldown."
        });
        p.Define("wind", "Wind", new Color(0.75f, 0.95f, 0.85f), "Gusts and tornadoes that launch people through the air.", "E gust   Z wind blade   Space jump / glide / fly   V tornado   X eye of the storm", new[] {
            "Wind", "E: a gust that pushes everything in front of you away.",
            "Gale I", "A stronger gust.",
            "Gale II", "It launches people.",
            "Gale III", "Hurricane force.",
            "Cutter I", "Z throws a wind blade that cuts skin.",
            "Cutter II", "Wind blades cut limbs off.",
            "Updraft I", "You jump very high, and falls don't hurt.",
            "Updraft II", "Hold Space in the air to glide on the wind.",
            "Updraft III", "Hold Space in the air to ride the air currents: you fly.",
            "Tornado I", "V: a small twister where you aim that throws light things about.",
            "Tornado II", "A tornado that picks people up and carries them away.",
            "Eye of the Storm", "X: for 8 seconds a storm whips round you, sweeping up everything and turning bullets, calm in the middle. 20 s cooldown."
        });
        p.Define("time", "Time", new Color(0.95f, 0.8f, 0.5f), "Slow time down around you. At the top of the tree, stop it completely.", "E slow time   Z freeze what you aim at   V freeze an area   X time stop", new[] {
            "Time", "E: slow time to half speed for 3 seconds.",
            "Slow I", "Lasts 5 seconds.",
            "Slow II", "Quarter speed.",
            "Slow III", "Time almost stops.",
            "Focus I", "You move at normal speed while everything else is slow.",
            "Focus II", "In slowed time you can see bullets fly, and dodge them.",
            "Freeze I", "Z stops time for the object you aim at for 5 seconds: it hangs where it is.",
            "Freeze II", "Works on people.",
            "Freeze III", "V stops time for everything moving within 4 m of where you aim.",
            "Momentum I", "Hits on frozen things are saved up and all land at once when time restarts.",
            "Momentum II", "Frozen things keep their speed and come back half as fast again.",
            "Time Stop", "X: stop time completely for 5 seconds. Only you move. 20 s cooldown."
        });
        p.Define("clones", "Clones", new Color(0.5f, 0.9f, 0.9f), "Make copies of yourself.", "E make clones   Z swap with a clone (Mind III)   X legion", new[] {
            "Clones", "E: one clone appears beside you for 10 seconds and copies your moves. Clones are a little see-through.",
            "Clones I", "Two clones.",
            "Clones II", "Three.",
            "Clones III", "Five.",
            "Lifetime I", "They last 30 seconds.",
            "Lifetime II", "They last until they're destroyed.",
            "Mind I", "Clones go after the nearest person and fight on their own.",
            "Mind II", "Clones punch whenever you do.",
            "Mind III", "Z swaps you with the clone you're aiming at.",
            "Decoy I", "Clones explode when they're hit.",
            "Decoy II", "Clones bleed and look completely real.",
            "Legion", "X: an army of ten of you that fights on its own for 20 seconds. 30 s cooldown."
        });
        p.Define("invis", "Invisibility", new Color(0.7f, 0.7f, 0.8f), "Vanish from sight, but your blood still shows.", "E vanish   Z hide what you aim at (Ambush III)   F punch   X phantom", new[] {
            "Invisibility", "E: invisible for 3 seconds, but only while you stand still. You see yourself as a faint shimmer; your blood still shows.",
            "Cloak I", "Stay invisible while you move.",
            "Cloak II", "Lasts 15 seconds.",
            "Cloak III", "As long as you like (E to show yourself).",
            "Silent I", "No bloody footprints.",
            "Silent II", "Your blood goes invisible too.",
            "Ambush I", "Your first punch from hiding does double damage.",
            "Ambush II", "Whoever you grab goes invisible too.",
            "Ambush III", "Z makes the person or thing you aim at invisible for 10 seconds.",
            "Flicker I", "Vanish the instant you're hit (8 s cooldown).",
            "Flicker II", "When you vanish you leave a visible copy of yourself standing there.",
            "Phantom", "X: completely invisible, and while you're still nothing hits you. X again to come back."
        });
        p.Define("phase", "Phase", new Color(0.7f, 0.55f, 1.0f), "Walk through walls, and bullets pass straight through you.", "E phase   Ctrl sink (Phase III)   Z reach inside   V hand turns solid   B phase them   X between worlds", new[] {
            "Phase", "E: phase for 1 second, bullets pass straight through you. 3 s cooldown.",
            "Phase I", "Phase for 3 seconds.",
            "Phase II", "While phased you walk through walls and pillars.",
            "Phase III", "While phased, hold Ctrl to sink through the floor; let go and you come back up where you're looking.",
            "Ghost Run I", "While you sprint you're phased, for as long as you keep running.",
            "Ghost Run II", "No cooldown.",
            "Phase Hand I", "Your punches go through walls to whoever is behind them.",
            "Phase Hand II", "Z: reach into whoever you aim at (close) and squeeze what's inside.",
            "Phase Hand III", "V: phase your hand into them and turn it solid: it bursts out through them.",
            "Phase Others I", "B: make the person you aim at phase: they sink into the floor and get stuck.",
            "Phase Others II", "B on a loose thing: it passes through walls for 3 seconds.",
            "Between Worlds", "X: always half phased. Bullets pass through, everything hurts a third as much and you walk through walls, but you still hit things. X again to come back."
        });
    }
}
