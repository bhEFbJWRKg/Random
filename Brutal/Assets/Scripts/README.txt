LOW-POLY STICKMAN, 3D

The 2D stickman rebuilt in 3D, built from his 2D sprites: same heights and joints, big ball head sitting right on the torso,
the torso as deep as the 2D one but wider across, upper arms, forearms, thighs and shins that narrow at the joints, ball hands, rounded feet.
No clothes, no face. Skin tone is random each spawn (untick Random Skin on HumanBody to pick your own).
The only things left from the 2D game are the character, his controller and animations, and the gore.
The inventory, gun, terrain, NPCs, dialogue and speech are all gone.

SETUP
1. Use a 3D project (Unity 6). Delete the old 2D Scripts folder, or start a new project.
2. Put the .cs files and the two shaders (HumanLowPoly, HumanSplat) in Assets/Scripts. For a built game,
   move the shaders into Assets/Resources.
   The scripts use the Burst and Collections packages. URP already brings them in; if Unity says "Unity.Burst" or
   "Unity.Collections" is missing, add them in Window > Package Manager (Unity Registry).
3. The controls use the Input System package (same as before). Player Settings > Active Input Handling: Input System or Both.
4. In an empty scene: GameObject > Create Empty, add the HumanSandbox component, press Play.
   It builds the arena and spawns him in the middle.

THE ARENA
A square of concrete 40 m across, walled in on all four sides (4 m walls), with eight pillars, four waist-high walls
round the middle and an L of low walls in each corner to take cover behind. Blood paints the floor and the tops of
things, not down the walls. Built by HumanArena.cs.

CRATES
A wooden crate sits in front of him at the start, and 6 drops a new one where you aim. They're real physics boxes:
walk into one to push it, grab it with the mouse (like him) to drag and throw it, stand on it. They take damage from
hard hits (thrown into a wall, dropped from high up, him landing on it), bullets (1, which go through the wood),
explosions (2), punches (4), and 3 smashes one outright. When one breaks, it comes apart into its beams and planks,
which fly off and are gone after about 2 seconds. Tune them on the HumanCrate component.

CONTROLS
Third person, behind him.
WASD move, Shift sprint, Ctrl or C crouch, Space jump, the mouse swings the camera round him, scroll zooms
Tab frees the mouse pointer (hold Right mouse to swing the camera then). Tab again locks it.
F3 his layers: skin, then muscle, then skeleton (the layers show the damage too)
Hold Left / Right mouse: his hands reach where you look and grab whatever they touch
Q go limp
T power tree (the game pauses while it's open)   O +1 upgrade point (for testing)   P meteor strike (Shift+P a shower)

THE WORLD
An endless world instead of the arena (Make World on the HumanSandbox component; untick it for the arena again, and
World Seed picks the world: the same number makes the same one). He starts on the ground near the middle.
- All of it is built of the same 20 cm cubes as the trees, rocks and buildings: grass, dirt, rock, cave rock, snow.
- Hills, valleys and now and then a mountain (snow on the highest peaks), with winding tunnels and big caverns
  underneath (down to 44 m below; bedrock under that) and a cave mouth opening to the surface here and there.
- All of it is voxels: explosions, craters, shockwaves, bullets, heavy landings and anything that slams into it dig
  into it. Tunnel right through a hill if you like. A chunk you've dug into comes back that way when you return.
- Trees (leafy ones low down, pines higher up, thick in the forests), rocks and boulders, bushes and tall grass. Trees,
  rocks and bushes are voxel objects like the arena walls: chop through a trunk and the top falls.
- It's made round you as you go (about 100 m each way) and dropped behind you; past that, the far horizon (low-detail
  hills and lakes, out to 250 or 400 m) carries on into the haze.
- Lakes and rivers: rivers wind across the land and join up the lakes in the low ground, with sandy shores, mud under
  the deeper water, and patches of dry golden grass and meadows of flowers. Villages have trodden dirt paths from the
  square to each door, and stay out of the water.
- Woods of different trees: leafy ones, birch groves (and birches by the water), autumn woods (orange, red or yellow),
  the odd big oak, pines up high; fallen logs, rings of mushrooms and big boulders. Their crowns sway in the wind, and
  the grass parts round anyone walking through it.

GRAPHICS SETTINGS (F2)
F2 opens the graphics settings (the game pauses; F2 or Esc closes them). Presets: MAX LOW, Low, Medium, High, Ultra, or
set each thing yourself. Everything shows straight away and is saved; the first time it starts on Ultra.
View distance, detail distance (trees and rocks), far horizon (off, 250 m, 400 m), shadows (off, low, medium, high,
ultra: how far and how sharp), object shadows (trees, rocks, buildings), ground shadows (hills), ambient occlusion,
anti-aliasing (FXAA, SMAA, MSAA 4x, TAA with sharpening), render scale, post effects (filmic colour, bloom, vignette),
grass (off, sparse, normal, dense), mist and sun rays (off, mist, mist + rays), depth of field, and the frame limit.
Not part of the presets: the time of day (morning, day, golden hour, dusk, night, or a day and night cycle of about
20 minutes) and the colour (Natural, Warm, Vivid, Moody).
Low is for weak machines: 64 m, no shadows, 85% render scale, no post effects, sparse grass.
The times of day (sun, moon, sky, fill colours, mist) are the list called Times in GameSettings.cs; 15:00 is the "Day"
look. The colour gradings are the list called Grades.
Shaders (all in Assets/Resources/Shaders): HumanLowPoly.shader (everything solid: takes the sun's shadows and the
ambient occlusion, the mist and sun rays, the sway), HumanSky.shader (the sky, the stars and the moon) and
HumanWater.shader (lakes and rivers).

BLUEPRINTS (buildings from 3D models)
voxelize.py (not in the zip, it's a Python script: keep it anywhere outside Assets) turns a 3D model into a voxel
blueprint. Once: pip install trimesh numpy pillow matplotlib scipy. Then:
  python voxelize.py house.glb --height 6
It writes house.bytes (the blueprint), house_preview.png (check it) and house.txt (a summary, layer by layer).
Models: .glb, .gltf, .obj, .ply, .stl (for .fbx, export it as .glb from Blender first). Low poly models with flat
colours come out best. --fill for solid things (statues, rocks); --height sets the real height in metres.
Put the .bytes files in Assets/Resources/Blueprints (make the folders). 9 builds the next one where you aim, facing
you: the ground there is cut flat to its floor, a stone footing goes under it down to the lowest ground, and trees,
bushes and rocks in its way go. It's a voxel object like the trees: it breaks, and what it held up falls.

WEAPONS
Knife, katana, broadsword, sledgehammer, grenade and a brick. They start on the floor in front of him; 8 lays them
all out again where you're aiming.
Pick up: hold Left or Right mouse with the dot on one within reach: it goes in that hand. Let go of the button.
Swing: hold that hand's button and the mouse moves that arm, anywhere: left and right round him, up and down, all the
way over his head and behind. The camera holds still while you do. The arm follows as fast as the weapon lets it: a
knife whips about, a broadsword or sledgehammer is slow to get going and slow to stop. How hard it hits comes from
how fast it's really moving. A blade that bites in and stops, or hits a wall, stops the arm there.
B throws (the hand whose button you're holding, or the right one, then the left). A blade landing point first stabs
in and sticks (pick it out again like any weapon); a thrown grenade goes off 3 s later.
A hand holding a weapon can't reach, grab, punch or be used by a power. Heavy weapons slow you: with the broadsword
or sledgehammer you can barely run. Heavier or stronger (Density, Giant, Rubber Titan), they weigh less to you.
No weapons: more than 3x your size, any smaller than normal, under 20 kg, or as a cloud (Swarm) or liquid (Ooze).
Blades cut as deep as the swing can push them: skin and fat give way easily, muscle less, bone takes a lot (soft
marrow inside). A cut that gets all the way across a limb takes it off. F1 shows the last hit.

POWERS (Clone Drone style)
When the game starts you choose your power. Then you unlock its tree one small upgrade at a time: press T to see the
tree, click an upgrade to unlock it (1 upgrade point each). You can only unlock an upgrade once the one below it is
unlocked. For now O gives you a point; later, winning a round will. Your powers stay when you respawn (R).

Regeneration (hover over an upgrade in the tree to see what it does):
  Regeneration      nothing heals until 1.5 s after the last hit. Then bruises fade, dents pop back out, skin-deep cuts
                    and grazes close. A lost limb disappears once it has landed and you're not looking at it (look
                    at it for 10 seconds and it dissolves away). With Stronger it melts into goo
                    instead (grey, or black at the top of Stronger) that's gone 2 seconds later. Skin only grows back up from
                    what's under it, so a deep wound stays open. Blood on him soaks back in so you can watch it heal.
  STRONGER (your blood becomes a fluid that hardens fast and strong: you make your own armour when you take damage)
                    Your blood (the drops, on you, on the floor) takes the fluid's colour: light grey at I, dark grey at
                    II, black at III, blacker and glassier with Primal. Armour hardens in the same colour.
  Stronger I        what heals comes back up to 2x tougher: bruises less, cuts and bullets go less deep and hurt less
                    there. Skin only (bruises just heal, no armour). Armour shows as grey cement.
  Stronger II       up to 3.5x, and now muscle and bone that grow back toughen too. The cement darkens.
  Stronger III      up to 5x: black, glassy obsidian.
  Wider I / II      the armour spreads about 2.5 cm / 5 cm round every wound that heals (needs Stronger I).
  BETTER (faster)
  Better I          muscle near the surface grows back too (slower than skin).
  Better II / III   everything heals 2x / 3.5x faster.
  PROFOUND (how deep it can heal)
  Profound I        deep muscle and bone grow back, broken bones mend (needs Better I).
  Profound II       no limits: lost limbs slowly grow back from the stump (all cement, or all obsidian, by your Stronger
                    level), limbs broken off part way grow back past the break.
  Primal Regeneration   needs Stronger III and Profound II: the fluid goes blacker and shinier than obsidian and
                    overfills, so skin it heals bulks out a few mm thicker; regrown limbs come back at full armour (5x),
                    a little thicker all over.
The speeds are on the HumanRegen component on the Human (while playing).

ELASTIC (the second power; F4 lets you change power while testing, your points come back)
  Elastic           hold Left/Right mouse (mouse locked): that hand shoots out to what you aim at (up to 3 m) and
                    grabs it. Nothing in reach: the arm doesn't stretch. His own arm stretches (same shape, longer,
                    a little thinner), a soft rubber arm that gives naturally and bends round corners. Let go: it
                    goes slack, drops and gets dragged back in. Only the slingshot pulls it dead straight.
                    F: rubber punch.
                    Swinging: hanging in the air from something that doesn't move, WASD pumps the swing. Build
                    momentum, let go at the top, grab the next thing with your other hand.
                    The moment a hand grabs, the arm's length then is its length: it never lets out by itself
                    (so you can swing). Scroll up: longer (up to your reach). Scroll down: shorter.
                    Holding two things: the scroll works both arms; on two things that can't move it stops before
                    it would pull you apart. Space does nothing then.
  Reach I/II/III    5 / 8 / 12 m. II: hold Space while holding one thing to reel in (stops when you let go).
                    III: grab walls.
                    Holding two walls or pillars he hangs calmly; arms fully out, his chest and belly stretch a little.
  Slingshot I       E: both hands grab the floor beside you. Walk back (or forward): harder and slower the further you
                    go, up to your reach. E again: fired the other way, much harder the further you went (12 to 60
                    m/s). No grabbing while slingshotting or for half a second after. 10 s cooldown.
  Slingshot II      holding something? E flings it where you aim instead (crates, loose limbs, people).
  Bounce I          no fall damage, he bounces. II: blunt hits do half. III: bullets bounce off him.
  Wrap I            yank: grab anything that can move (people, crates, loose limbs) and sweep your aim to swing it on
                    the end of your arm; let go mid-swing to throw it. Your grip can't be broken. 7.5 s rest after a throw.
                    II: twice as strong. Light things swing like a feather, heavy ones lag and sag; Rubber Titan
                    lifts ten times as much. The holding hand never hurts what it holds (only F does damage); a
                    thrown thing gets hurt by what it hits.
  Rubber Titan      needs Reach III + Bounce III. X: grow half as big again (really taller) for 10 s, reach 1.5x,
                    punches launch. 20 s cooldown.

THE OTHER POWERS (F4 to choose; every power has F = punch; 7 drops a practice dummy to try them on)
Every power's tree, with what each upgrade does and its keys, is in the game: F4 (hover a card) and T.
Powers that work so far:
  Density           E heavy, Z light. The same key again: back to normal, and that key rests 2 s (E then Z is fine).
                    Heavy looks more like iron with each Iron upgrade (polished silver by Iron III). Iron: heavier,
                    harder punches, can't be knocked over, bullets flatten. Hard heavy landings dig craters in the
                    floor. Crush: land on people; Crush II: landings send out a shockwave. Feather: slow fall, and
                    hold Space in the air to glide like a skydiver (a head-first dive, arms swept back, legs
                    together, air streaming off hands and feet when fast): look down to dive and
                    pick up speed, look up to climb. Feather I slow, II fast but wobbly, III fast and steady.
                    Switch: instant change; light jump then E at the top = meteor (big shockwave and crater).
                    X Neutron Star: 6 s pulling everything within 10 m in, then throws it all back out.
  Bone Blades       E blades out/in, F slash. Spines on the back, Z spine darts. Plating armour. X extra bone arms.
  Ooze              E liquid (bullets pass through). Seep through crates, Z seep through the floor. Engulf people.
                    V splash into puddles and reform. X wave.
  Giant             E grow (up to 5x), Z shrink (down to an eighth). Stomps, micro punch. X smallest/biggest.
                    The most likely one to need fixing: scaling a ragdoll while it moves is tricky.
  Swarm             E burst into a cloud (WASD, Space, Ctrl to steer). Stings, Z sends a swarm, reforming
                    regrows limbs. X hive of little stickmen.
  Speed             Shift sprint up to 10x with afterimages, run up walls, E whirlwind, reflexes steer you round
                    things while you sprint, F flurry while sprinting. X lightspeed and a sonic boom.
  Flight            Space again in the air to fly (Space twice to stop), Shift boost. Z dive, E flap
                    (whirlwind with Wings II), carry people or crates. X skyfall.

HOW HE MOVES (Euphoria style)
A clean walk and run animation, built from real human gait data, is the pose his body follows: his muscles pull toward
it and a hidden force holds his knees and feet to it. On top of that he balances like a person: shoved, hit, or
stopping too sharply, he stumbles in whatever direction his weight is going (back and sideways too) with his arms out,
and if he can't catch himself he falls, throwing his arms out to the ground. Shot or hurt he reaches for the wound;
badly hurt on the ground he clutches his worst wound, curls up and writhes.
Tune it on HumanMotion: Gait (stride lengths, Foot Hold, lean) and Euphoria (Step Balance, Stagger From Hits, reflexes).

GRABBING HIM AND THE TEST KEYS
Tab frees the mouse pointer (Tab again locks it).
With the pointer free: point at any part of him, hold Left mouse to grab it and drag him around, scroll to pull him
closer or push him away, let go to drop or throw him. The test keys hit whatever the pointer is on.
With the mouse locked: the test keys hit what's under the dot in the middle of the screen, hold G to grab it.
1 shoot   2 explosion (on him: blows a chunk out, on the floor: explosion)   3 cut off the part
4 punch   5 shove him over   6 drop a crate   R respawn   F1 show the readout

PERFORMANCE REPORT (F9)
Press F9 and for 5 seconds it records where each frame's time goes, then saves a JSON file to your Desktop
(StickmanPerf_<date>_<time>.json) and shows the path on screen and in the Console. Most expensive first, it lists:
frame times and fps, Unity's own numbers (physics, rendering, draw calls, triangles, garbage), every one of our
scripts per object with its milliseconds per frame and share of the frame, heavy jobs like rebuilding a wounded body
part, every object in the scene with its triangles, shadow casters and awake physics bodies, and some plain hints.
Unity's own numbers need the editor or a Development Build.
For honest numbers in the editor: switch the editor to Release mode (the little bug icon at the bottom right of the
editor, "Switch to release mode"), close the Scene view tab while playing, and play at the size you'll really play at.
Debug mode makes all script code several times slower. Change the length or folder on the HumanProfiler
component (on the same object as HumanSandbox). It costs nothing when it isn't recording.

BUILD 191 (hard impacts: flattened and split, not scooped out)

What was wrong: a hard landing or slam scooped a ball of flesh out of every part that touched (past 20 m/s), and past
32 m/s blew each of them open. Each bounce after counted as a new hit. So one fall left round holes all over him, and a
hole through an elbow or a wrist left the rest of the limb hanging on with a gap, as if it had come apart.

What it does now (HumanGore.ImpactGore, HumanHealth.Impact), going by what blunt trauma really does:
- One slam, one injury: for half a second after a part's hit, more contacts only count if they're harder.
- Blunt force doesn't remove flesh. Past 20 m/s the part flattens where it hit (up to 45% of its thickness, never
  through), the skin splits in a star across the spot, and it bleeds. The trunk bleeds inside (liver, spleen, aorta),
  the skull fractures then crushes (brain damage grows with speed).
- From 6 m/s: bruising and a shallow dent. From 10 m/s: the skin splits. From 14 m/s: the limb that hit breaks
  (open fracture). These were already there and stay.
- Past 55 m/s (about a skydiver's top speed; only powers get there): the head and trunk rupture, and a limb that takes
  the hit is torn off at its joint, whole. No more limbs hollowed out and left hanging.

BUILD 190 (Miami built from our own buildings: real sizes and heights, wider streets, better trees)

The buildings. Build 188 put each building up on its exact real outline, cube by cube, with plain bands of wall and
glass: flat striped blocks, nothing like the city's own buildings. Now the map only says where each building stands,
how big and tall it is and what it's for, and the city's own buildings are built there (Dress and CityLooks: the
forms, windows, balconies, shops, rooms and roofs the made-up city had, in Miami's colours by neighbourhood).
- Our buildings stand square to the grid. A real building turned less than 8 degrees gets a box its own length and
  width. One turned more gets the biggest square box that fits inside its real outline, so it never sits out over its
  street (a third of Miami's buildings are turned more than 5 degrees).
- A tower mapped in parts stands as its parts: the podium and the tower on it, each its own building.
- They're put down tallest first; each one after is kept off the streets and trimmed back off the ones already there.
  Anything longer than 90 m is split in two with a 4 m alley between (no more one 277 m Brickell City Centre).
- Houses come out as the city's houses (pitched barrel tile roofs on the islands and in The Roads).
(CityReal.cs: Candidates, Fit, PlaceReal, OffStreets, RealBuilding.)

Starting: Miami has hundreds of towers, and working out a curved tower's shape (wave, twist, stacked, tiered) takes
about 40 ms. Every building's shape is now worked out at the start on all the cores at once (CityBuildings.cs,
Skyline), not one at a time.

The streets (the converter, Tools/build.py, and a new MiamiMap.bytes): lanes 3.6 m wide (were 3.3), a 2.4 m parking
strip each side of two-way city streets, sidewalks 3 m wide (were 2.2). The zebra crossings' bars now run along the
traffic, across the way you walk (they ran the wrong way: long jagged lines).

The trees: street trees in pits at the sidewalk's outer edge, at least 2 m from a road and 3 m from a crossing, spaced
16 to 22 m apart (were 11 to 15): 42,000 trees, down from 58,600. The game also drops any tree within 1.8 m of a road
or crossing. Palms are fuller: taller (7 to 12 m), thicker trunks (wider at the foot), straighter, more and longer
fronds (TreeGen.cs; the nature world's palms too).

BUILD 189 (Miami loads fast: giant buildings no longer block the loading screen)

Two causes, both fixed.

1. The stand-ins (the simple far shapes of every building) took 33 s at the start. To get each real building's
outline, every 0.2 m cube was tested against every edge of its footprint, on up to 25 storeys, for all 9,131
buildings. Now each row of cubes finds where it crosses the edges once and is filled between them (CityFacades.cs,
FillRings). Same cubes, far less work. Making a building's full cubes uses the same code, so towers are made faster
too (SLS Lux took 6.4 s).

The stand-ins themselves were also far too big: 26 million corners. A real building's far shape was its outline cut
into 1 m boxes, each with wall bands on every storey, most of them hidden inside the building (Panorama Tower alone
was 115 boxes). Now a real building's stand-in is its own outline put up: a wall along each edge with the same wall and
glass bands per storey, and a flat roof (CityBuildings.cs, StandInReal). Far fewer corners, a faster start and a
lighter frame, and rotated buildings have straight walls from afar instead of steps. (A courtyard under a roof part
is left open; the solid stand-in boxes you bump into are unchanged.)

Also: the console now says how long the start took: "City startup: ground, buildings (stand-ins, far land)" and
"City: loaded N of N buildings round you in X s".

2. The loading screen waits until every building within 90 m of you is made. You start next to
Brickell City Centre, which OpenStreetMap has as one building, 277 x 197 m and 130 m tall: about 1.8 GB of cubes,
more than the whole building memory budget. The code that picks the next building always took the nearest one, and
when it didn't fit it stopped there. So it waited on that one for ever, the small shops beside it were never made,
and the loading screen only ended at its 60 second time limit.

The fix (CityBuildings.cs, Scan): a building that can't fit is skipped (it stays a solid stand-in) and the next
nearest one is made instead. One too big for the whole budget no longer knocks down other buildings to make room.
Loading now ends as soon as everything near you that fits is made. The tall towers (SLS Lux, 58 floors) still take
a few seconds each to make, on worker threads.

BUILD 188 (the real Miami: coastline, streets, bridges, buildings from OpenStreetMap)
The city is no longer the made-up Montreal (river island, mountain, canal). It's central Miami at real scale, 8 km
square: from Little Havana's east side to the Atlantic past South Beach, and from the Rickenbacker Causeway north to
the Design District. New files: CityReal.cs, Assets/Resources/MiamiMap.bytes (the map, 25 MB), and Tools/miami (the
converter, Python: run load.py, river.py, land.py, build.py, write.py in that order on a new Miami.osm.pbf from
download.bbbike.org/osm/bbbike/Miami to make the map again).
Map data (c) OpenStreetMap contributors, ODbL 1.0 (shown on the map screen).
- Land and water: the real coastline, Biscayne Bay (shallow, 2 to 3 m), the Atlantic (deeper further out), the Miami
  River winding in from the bay, the canals, and every island: Brickell Key, Watson, PortMiami, Palm, Star, Hibiscus,
  the Venetians, Belle Isle, the Sunset Islands, Fisher, Virginia Key, Miami Beach. Flat, a metre or so above the
  water. Beaches where the map has sand, seawalls along most of the bay, riprap by the breakwaters. No mountain.
- Roads: all 21,000 of them on their real paths, at their real widths and lanes, at any angle: a yellow line down
  two-way roads, white dashes between lanes, sidewalks along the streets, the marked crossings, the piers.
- Bridges: the causeways (MacArthur, Venetian, Rickenbacker), the drawbridges over the river, I-95 and I-395, the
  Metrorail and Metromover tracks, as decks on pillars, up to 20 m over the ship channel, with ramps down to the
  street where they meet it.
- Buildings: 9,131 on their real outlines (any shape, courtyards included) and, where the map has it (two thirds of
  them), their real heights. Towers mapped in parts get their podium and set-back tops. Their use where the map says
  it (apartments, hotel, office, school, shop...); where it doesn't, worked out from the neighbourhood, the ground
  they stand on and their size.
- Neighbourhoods, each built its own way: South Beach (Art Deco pastels, white trim, ribbon windows, awnings),
  Miami Beach, Brickell, Downtown and Edgewater (glass towers, white condos with balconies), the islands and The
  Roads (pale stucco villas, barrel tile roofs), Wynwood (warehouses in bright murals), Overtown and Little Havana
  (low block buildings in faded pastels, shops with awnings), PortMiami. No brick or greystone.
- Trees: 58,000: royal and coconut palms down the streets and along the beach, live oaks over the old streets and
  the islands, mangroves and sea grape by the water, shade trees in the parks. No maples.
- You start in Brickell, on the sidewalk by Brickell City Centre. The map (M) is titled Miami and shows the real
  names (Downtown, Brickell, Wynwood, South Beach, the islands...).
Not in yet: the buildings' looks up close are still worked out by rules (the map has outlines and heights, not
facades); no landmark buildings modelled by hand; tunnels (the PortMiami tunnel) left out; the far stand-ins of
buildings at an angle are boxes; the sky and light aren't tuned for Miami yet.

BUILD 187 (breaking a tree only redoes the spot you hit)
Breaking a cube on a tree (or a rock, or anything standing) used to redo far more than the spot hit:
- Every little clump knocked loose remade the whole object's meshes again on its own. Now everything that comes
  loose is worked out first, and only the blocks that changed are remade, once.
- The check for what came loose walked the whole tree every hit, and the first hit anywhere also dropped every
  clump of leaves the tree was made with floating free (remaking every block they were in). Now it only looks at
  the cubes touching what just went, with one reused array instead of hash sets.
- Measured on its own in the editor: a punch into an oak's leaves 31 to 34 ms before, 2 to 10 ms now; a bullet
  11 to 14 ms before, 2 to 5 ms now.
- Still slow: cutting right through a trunk makes the whole crown a falling piece at once (about 200 ms on an oak).

BUILD 186 (impacts from engineering: contact, plates, fracture, momentum)
Build 185's impacts were tuned numbers (a volume energy, a stress fraction, made-up stopping distances and shares).
This replaces them with the standard engineering models, and every material value now comes from test data or a
design code. New file: Mech.cs (each material's stiffness, its strength in compression, tension and shear, its
fracture energy, its rebar, a soil's bearing capacity, with sources). Impacts.cs rewritten.
- Contact (Hertz): the peak force, how wide the contact is and its pressure, from both things' stiffness. Flesh is
  soft (a body hitting a wall at running speed peaks at about 20 kN, as crash tests measure); Density's iron gets
  stiffer with each level up to steel's.
- The wall is a plate (its real layers, its structural one the stiffest), held where its construction holds it:
  grouted cells, tie beams, columns and slabs are supports; a window or a hole is a free edge (weaker). It bends
  under the blow; the energy is shared between the contact and the bending, and the part of the wall that moves
  with the hit counts (the collision's reduced mass).
- Strength at the rate it's loaded: concrete, masonry and stone by the CEB-FIP 1990 rate factors, steel by
  Cowper-Symonds.
- Three ways to fail, each against its own strength: crushing under the contact (beyond 1.7 f'c bearing, ACI 318:
  a crater), punching shear (ACI 318 two-way shear: a cone pushed out), and bending (yield lines: an unreinforced
  panel cracks and breaks out between its supports; a reinforced one bends and holds unless its hinges turn past
  5 degrees, UFC 3-340-02).
- Through or not: what breaks out is carried along (momentum), the cracks round it cost each layer's fracture
  energy, the rebar crossing them yields and tears, and the crushing costs its energy. Energy left: through, at the
  speed that leaves; none: it stops, and if it nearly went, the back face scabs off.
- The ground: the same contact; if its pressure beats the ground's bearing capacity, the energy that went into the
  ground over that pressure is the crater's volume.
- Checked against real tests (the formulas run outside Unity):
  - Reinforced concrete: the speeds hard objects get through at land within about 30% of the CEA-EDF formula
    (fitted to real missile tests) from 20 kg to 1 t, 10 to 40 cm thick. The plug's exit cone (1.5 x thickness)
    is the one value set to fit that.
  - Impact glass: the Miami-Dade TAS 201 missile (a 4.1 kg 2x4 at 15.2 m/s) cracks the pane and is held, as
    certified glass does. A man hitting it at 6 m/s is held too; at 9 m/s he goes through.
  - A man running at 8 m/s into a block wall, an office partition or a house stud wall: he bounces off, nothing
    breaks. A man thrown at 25 m/s into a hollow block wall breaks the panel and goes through.
  - Iron III (400 kg) breaks a hollow block panel even at 3 m/s (like a wrecking ball). Through a grouted cell or a
    concrete slab it needs about 16 to 20 m/s.
  - Ground: a man falling 5 m onto soil leaves nothing; Iron III landing at 10 m/s on soil, a crater 0.4 m in radius;
    at 25 m/s, 0.8 m. On asphalt or a concrete sidewalk, barely anything.
- Office and flat partitions are now steel studs (they were batts, which made them paper).
- Still not modelled: the building as a whole moving or racking, friction in glancing blows, cracks spreading
  after the hit. The assumptions that remain: a limb hit carries half the body's mass, flesh's stiffness, and the
  plug cone above.

BUILD 185 (real impacts: energy, force and material break walls and ground)
Before, walls and ceilings only broke when a hit's impulse passed a fixed number (whatever they were made of), and
the ground had its own fixed numbers (and Density's own crater). Now one physical rule does walls, ceilings, floors,
trees, rocks and the ground, for bodies and anything loose. New file: Impacts.cs.
- The blow: its mass (a whole body if its trunk or head hits, half if a limb; Density's weight counts), its speed
  into the surface, and its energy, 1/2 m v^2.
- Does it break? A soft body squashes over about 12 cm as it stops, iron over about 1 cm, so iron hits with about
  ten times the force at the same speed. That force over the contact has to beat a tenth of the material's
  crushing strength (walls crack and bend long before they crush). A normal man running into a block wall bounces
  off; Iron III at the same speed breaks it.
- How much breaks: a soft body puts about a quarter of its energy into what it hits (the rest goes into him), iron
  up to 90%. That energy is spent cube by cube, each costing what its core takes to smash: hollow block, stucco,
  foam, insulation, soil, sand and asphalt about 1.2 kJ a cube; grouted block 2.4 kJ; concrete (sidewalks, slabs) 4.8 kJ;
  reinforced concrete 5.6 kJ; steel 64 kJ; a glass pane 150 J (it shatters whole).
- Through: if the hole goes right through, he carries on out the far side with the energy he has left.
- Ground: the energy that goes in digs a bowl of that volume (so soft soil craters far more than a concrete
  sidewalk). Density's own landing crater is gone (Impacts makes it); Crush II's shockwave and the meteor stay.
- Rough numbers: Iron III (400 kg) at 10 m/s carries 20 kJ, about 11 cubes of a house wall: just through a 2-cube
  wall. At 20 m/s, 80 kJ: through it with speed to spare. Through reinforced concrete it takes about 300 kJ.
  A normal man falling 5 m onto soil: barely a dent.
- Not changed: bullets (they already go cube by cube), explosions and powers' own blasts, the Giant's own wall
  smashing.

BUILD 184 (glass solid from afar, nothing drawn behind it)
- Windows further than 10 m away are now solid dark glass: they reflect the sky (more the flatter you look) and
  catch the sun's glint, but the rooms behind them aren't traced or drawn. Within 10 m you can see through, and
  what's behind is drawn plainly (its colour, sun and sky, no material detail, shadows or occlusion). The glass
  over it is less see-through than before. The distance is VoxelWorld.GlassNear.
- The city already hid blocks the camera can't see (VoxelWorld.Cull: a few rays from the eye to each block, done a
  little each frame), but it counted every window as see-through, so almost nothing behind a building was ever
  hidden. Now glass further than 10 m counts as a wall too, so whole blocks behind buildings stop being drawn
  (they still cast their shadows and keep their colliders). Leaves and near glass still let it see through.
- Each pixel of a wall also stops at far glass instead of tracing on through the rooms behind, which was the
  expensive part of looking at glass towers (not measured yet).
- Known: a hidden block is checked again every 0.1 to 0.6 s (sooner when near), so walking up to a window can
  show a moment's gap behind it before the block comes back.

BUILD 183 (every building built like the real thing)
Every building in the city is now put together the way it is in Miami, and every cube has two layers: what you see
(its finish: stucco, paint, brick, drywall, tile) and what's inside it (its core). Shoot or blow a hole in a wall and
the broken faces show the core; the core is also what the cube weighs, how strong it is and what a bullet does in it.
New file: CityConstruction.cs.
- Houses (concrete block and stucco): 8 in hollow block walls; grouted cells with rebar at every corner, beside every
  window and door and every 48 in; a concrete tie beam round the top of each storey and a lintel over every opening;
  stucco outside, foam and drywall inside; stud partitions with drywall; tile on a slab, upstairs tile on plywood
  over floor trusses with a drywall ceiling under them.
- House roofs: a real hip roof (an old frame house gets a gable). Wood trusses every 24 in with posts, an attic
  inside, blown insulation on the ceiling, plywood under clay barrel tile, flat concrete tile or shingles, a 2 cube
  overhang with a white aluminium fascia and a vented soffit.
- Old frame houses: studs and batts, plywood, painted wood siding.
- Towers, hospitals, schools, police, fire stations, apartment and hotel blocks over 3 storeys: concrete frame.
  Columns at the corners and every 6 m, beams round every floor, concrete slabs, a concrete core round the stairs and
  lift, block infill, columns inside on an 8 m grid where the floor is open. Some glass offices are steel frame
  (steel columns, beams, concrete on steel deck).
- Shops, restaurants, banks (2 storeys or less): block walls with grouted cells, bar joists and deck, a tile ceiling
  under them, a white membrane roof on foam.
- Warehouses and factories: concrete tilt-up wall panels, steel columns inside, a bare deck, a membrane roof.
- Inside everywhere but houses: ceiling tiles (or drywall in flats and hotels) with sprinkler heads every 3 m and
  air diffusers; steel stud partitions (sound batts between flats).
- New materials, each with its own look close up: hollow block, grouted block with rebar, reinforced concrete
  (rebar showing), stucco, fibreglass batts, mineral wool, foam board, plywood, clay tile, concrete tile, shingles,
  roof membrane, ceiling tile, sheet metal, concrete on steel deck, wood framing.
- The saved city from earlier builds is thrown away once (it is rebuilt fresh): the cubes changed.
Not in this build yet: garage doors, AC units and pads, driveways and garden walls (no room in the grid round a
building for them yet), suspended ceilings with a real gap above them (the ceiling is the slab's underside).

BUILD 182 (people in the city off for now)
- The crowd is off: HumanSandbox has a new City People tick box (off). Tick it to bring the 20 walkers back; all of
  CityCrowd is still there as it was.

BUILD 181 (hard landings no longer tear limbs off)
- A hard impact (a fall, being thrown into a wall, hitting the ground at speed) still splits the skin, breaks bones
  out through the limb, crushes parts and bursts them open, bleeds and kills, but it never takes a limb off any more.
  Three things used to: over 32 m/s the part was cut off outright; the burst wound could split a limb in two or tear a
  hand or foot off; and a part beaten far below zero health came off. While a landing is being dealt
  (HumanHealth.Impacting) none of those happen. Blades, bullets, blasts and powers still cut limbs off as before.

BUILD 180 (the crowd stops making new bodies all the time)
- The lag in your report: making a person (a whole voxel body) takes about 150 ms, and the crowd was doing it every
  2 to 3 seconds, because everyone who walked out of range (48 m) was destroyed and a new one made. Each was a hitch
  (the 158 ms spike), plus the garbage it leaves (up to 24 MB in one frame, then the garbage collector's own pauses).
- Now someone who walks out of range unhurt is picked up and put down on a new sidewalk near you (a few
  microseconds); only the hurt and the dead are cleared and replaced.
- The first 20 are made while the city's loading screen is up (one a frame, the game is paused then anyway), so the
  hitches of making them don't happen while you play. After a long jump on the map the loading screen comes back
  and the crowd moves with you the same way.

BUILD 179 (B blocks, punches don't knock you down, people on the sidewalks)
- Hold B to block. Standing, both forearms come up in front of his face (a punch still wins: the punching arm goes,
  the other keeps guard). In the air, or tumbling along the ground, he tucks into a cannonball instead: knees to his
  chest, arms round his shins, head down. Other people can block too (HumanMotion.aiBlock).
- Punches no longer knock anyone over or out. A punch still bruises, hurts and can break a bone, but it doesn't stun
  him into a fall, concuss him, hurt his brain, make him stumble, or drop him out of a move into the ragdoll. Its
  shove used to go all into the part it hit (the head flew at about 10 m/s and took him over with it); on his feet,
  85% of it now pushes all of him back a step and 15% snaps the part that was hit. Someone already down or dead
  still takes the whole shove where it hits. Falls, shoves, blasts and the powers that knock people down (Iron, Surge, Stomp...) are
  as before.
- People in the city (new: CityCrowd.cs, put on by HumanSandbox in the city). Up to 20 at once, each a full person
  (same body, gore and health as you, random skin), made one at a time on sidewalks 22 to 44 m from you (behind the
  camera where it can) and taken away once they're further than the ground's colliders reach (48 m from the camera;
  past that the ground is only drawn and they'd drop through it). They walk their sidewalks on their own line at their own pace,
  cross at the zebras, sometimes turn the corner, turn round at dead ends and step round each other, you, and
  anything standing on the sidewalk (they look further ahead when running).
  A gunshot (heard 45 m), an explosion (60 m) or someone hurt or killed near them (18 m): they run (a hard run, 4 to 5 m/s,
  not a flat-out sprint: sidewalks are full of trees and posts) along the streets away from it for 8 to 15 s, then calm down (someone hurt while already running, from a fall or a bump,
  doesn't set everyone off again). Knocked over, they get up by themselves; dead, they stay a
  minute and are cleared when you're not looking. Count, distances and how far they hear are on the CityCrowd
  component (on the same object as HumanSandbox).
- Someone who isn't you now looks where he's going, not where your camera looks.

BUILD 178 (less blood, bleeding stops at 3 L)
- Fewer blood drops: Blood Amount on HumanGore is back to 1 (it was 2.2 since build 158), so every wound's burst,
  spurt, drip and splash throws less than half as many, and at most 1,200 drops fly at once (was 2,500).
- A limit on bleeding out: each body counts the blood it actually lets out (every drop by its size, what runs onto
  the floor under him, splashes). Once that reaches Bleed Limit on HumanGore (3 litres; a person holds about 5) he's
  run dry: no more drops, pools or trickles, and his wounds stop bleeding in the health model too (the blood he's
  already lost stays lost).
- No more blood appearing out of nowhere around him: a hard landing used to paint up to about 290 splats straight onto
  the floor in a circle up to 2.3 m wide, plus a pool of up to 11 litres in the middle, all at once with nothing flying
  there. Now it's a smear where he hit and up to 90 real drops thrown out low from that spot; the splatter and the pool
  are what those drops leave where they land (and the 3 litre limit counts them).

BUILD 177 (blood stays put on Direct3D)
- Fixed: blood on the ground moved depending on where you looked, and smeared into long streaks. Read back from the
  graphics card, a pool recorded right under the body was painted at the wrong place north to south (right east to
  west), and the paint was spread over 19 m. On Direct3D (this machine: Direct3D 12) the splats were drawn into the
  ground's blood map mirrored north to south round its middle, and that middle follows the camera: so every time the
  map moved along with you, the blood jumped, and old blood got dragged along.
- HumanSplat.shader now puts its splats (and the map's shift) straight where they belong on the map, flipped only
  on the graphics APIs whose textures start at the top. Painting and reading the map agree on all of them.

BUILD 176 (blood pools under the body)
- Fixed: blood pooled beside a body instead of under it. A pool stayed where its first drop landed, and blood landing
  within its reach (up to 0.8 m, wider the more it held) was added to it and painted there. So after he was shot,
  fell and slid, everything he bled lying still went into the little pool where the first drops had landed, up to
  most of a metre away, and kept growing there.
- Now a pool's middle is where its blood came from, each lot weighted by how much it was: blood running off a body
  lying still pulls the pool under the wound, and what was already painted stays where it fell. The same for pools
  on building floors (their stain moves with them).

BUILD 175 (a real city: Montreal-like map, neighbourhoods, trees where they belong)
The city's map is remade (CityMap), laid out like Montreal and moved, bent, sized and sometimes mirrored by the seed:
- Land: a big island north of a wide river (the city), the south shore across it, a park island in the river off
  downtown. No more scattered islands. A canal runs from the old port inland, with a railway and a station beside
  it. A forested mountain park rises behind downtown (up to about 120 m, an uneven outline, rock at the top).
- Bridges: three long ones straight across the river along avenues (one passes over the park island), standing up
  to about 17 m over the water with long ramps; low humped ones where avenues and some streets cross the canal.
- One street grid across both shores, the cross streets close together through the old town and downtown and
  further apart beyond; alleys down the middle of the plateau's and the poor streets' blocks.
- Neighbourhoods, each built its own way:
  downtown: a core of towers with older mid-rises between them, wall to wall along the streets, plazas
  old town (by the old port): stone and brick, 3 to 6 storeys, wall to wall
  the plateau: brick and greystone row houses of 2 or 3 storeys with balconies and little front yards, shops on
    the avenues, back yards with trees, alleys
  the heights (on the mountain's far side from the port): big stone and brick houses in deep gardens, trees all round
  the poor streets (by the canal and in the far end): sooty brick walk-ups, bare yards, empty lots, few trees
  the suburbs (the north end, the south shore): detached houses with yards
  industry along the canal and the south shore, the port's warehouses and container yards
  parks here and there (more in the leafy neighbourhoods), car parks downtown
- Colour: most buildings are now their real materials (glass, stone, brick, concrete). Painted ones are likelier on
  the plateau and in the suburbs (about a third to two fifths), rare downtown and in the old town. Odd shapes only
  for some of downtown's towers, and gentler (most don't twist).
- Trees: the map places every one itself: the mountain's forest (pines near the top), parks (groves and clearings),
  street trees along the curbs (thick in the leafy streets, sparse downtown and in the poor ones, none by the
  factories, none at the corners), yard and garden trees clear of the buildings, the park island and the open
  banks. Then every tree is checked: none on a road, a crossing or the railway, none in or touching a building.
  Mostly maples in autumn colours, with oaks, birches, plain broadleaves, the odd blossom.
- The map (M) names the places: Downtown, Old Town, The Mountain, The Heights, The Plateau, Canal District, the
  East or West End, The Port, North End, South Shore, Park Island.
- Checked outside Unity (the map built from five seeds, drawn and looked at): about 1.3 s to make, 11,500 to 13,000
  buildings, 40,000 to 44,000 trees, 8 to 10 bridges, and 0 trees on roads or in buildings. Not run in Unity.

BUILD 174 (colourful city: random shapes, colour schemes, plants everywhere)
New file: CityLooks.cs. Every building rolls a recipe from its own seed (and the city's seed is new every play):
- Shape (most towers, about half the mid-rises and hotels): the base seen from above (square, squircle, circle or
  oval, diamond, triangle to octagon, a star of 4 to 8 points, a flower, a gear, a cross, a lens, a blob, twin
  towers with a bridge, a square with bitten corners, Jenga-like stacked blocks, a long octagon, a pebble), its own
  proportions and turn; how tall (from a bit lower than planned to nearly twice as tall); the profile up it
  (straight, tapering, flaring, bulging, hourglass, setbacks, waving in and out, narrow base under a wide top,
  spindle, ziggurat); a twist (none, or up to three quarters of a turn, smooth or in steps); a lean (none, one way,
  an S); floors whose edges ripple round the building; a planted spiral terrace winding up it. If a shape leaves no
  room for the stairs all the way up it's calmed (no lean, twist or spiral) before it would fall back to a box.
- Colour: 30 colours per building along a path or a set of hues (one family, neighbouring hues, sunset,
  complementary, triad, rainbow, candy, earth, ocean, citrus, neon, neutrals with one loud colour, forest, berry,
  desert, ice), pastel, bright, deep or muted; laid on 13 ways (one colour, a gradient up it, bands, random
  coloured panels, stripes, each side its own, checkerboard, two-tone, a rainbow round it, mosaic, diagonal bands,
  a gradient along it, each band its own); on the walls, on the floor edges only (white walls, coloured slabs), or
  both; coloured slab rings sticking out at each floor, straight or waving; tinted glass (blue, teal, green, gold,
  bronze, rose, violet, smoke, silver, or a tint of its own colours). Rows of houses and shops are mostly one bright
  colour each with white trim. Brick mostly stays brick. Public buildings keep their colours. The colours show from
  afar too (the stand-ins).
- Plants on buildings: ivy climbing from the ground (patchy, on some sides or all), window boxes of flowers, terrace
  gardens wherever a building steps in (lawn, bushes, small trees), roof gardens with trees; five greens and flowers
  in the building's own colours.
- Plants in the city: trees and bushes in the parks (each park its own mix: oaks, birches, cherries in blossom,
  autumn colours), rows down the grass medians, street trees along the curbs, a few in the plazas, palms on the
  waterfront, jungle on the hills.
- New palette numbers: 28 lawn, 29 planting bed, 30 to 59 the building's paints, 60 to 69 leaves and flowers (leaves
  moved up from 30).
- Fixed from build 171: when the ground's mesh needed a bigger buffer it started its job without the materials'
  tables (an error each time that happened).
- Checked outside Unity: 400 recipes rolled, 80% of towers got a recipe shape, all 14 bases come up about equally,
  and every one keeps room for the stairs on every storey. Not run in Unity. Watch for: how long a building takes to
  appear (painting and planting add a little to each one's worker time) and the frame rate in a park.

BUILD 173 (disk memory, a new city each time, sparks only off what sparks)
New file: CityMemory.cs.
- Disk memory: when a city building goes down because you've gone too far from it, its cubes are written to the disk
  (on a worker thread, compressed), damage and all. Coming back, it's read from the disk instead of being worked out
  again: the disk does the processor's work, and the holes you blew in it are still there (broken edges too). It's
  all in a folder of its own in Unity's temporary cache folder, deleted when the game stops (a folder left by a crash
  is cleared the next time). Top right shows it working: buildings kept and the room they take, how many came back
  from the disk (and how many of those still damaged), how many were made fresh, and how long the last read and the
  last make took.
- A new city every time you press Play (New City Each Time, on by default; untick it and put a seed in City Seed to
  keep one). The seed shows on screen and in the Console.
- Sparks off friction now go by what he's scraping along (Matter): the most off steel and rock, some off concrete and
  brick, a little off asphalt and gravel, none off soil, grass, sand, snow, wood, plaster or another body.
- Fixed a bug from build 166: every city building drew all of its blocks at once, on the main thread, the moment it
  was made (an "else" had ended up on the wrong line), so the few-blocks-a-frame drawing and the boxes and textures
  worked out on the worker threads were never used. They are now. Loose pieces that break off are drawn (and get
  their collision boxes) straight away again, as before build 166.
- Not run in Unity. Watch for: the first frames after a building appears (should be smoother), and whether any new
  city comes out wrong (tell me its seed).

BUILD 172 (craters redone: on the real ground, no floating fill)
From build 171's screenshots: craters left floating slabs of fill in the air, piled up into big flat mounds when
craters landed on craters, and turned the paving round them into fill.
- The cause: the rim was put into any air near the height of the blast, whether or not there was ground under it,
  and every crater added more on top of the last.
- Now a crater is worked out once, when it goes off, column by column on the ground's real surface (like the test
  map's floor, which is a height per column): for each column round it, where its top was and where it is now. The
  bowl digs down from there, the rim and the debris are laid on top of it, and nothing else is touched. Fill only
  ever lies on ground; a column with no ground near the crater's height (over a drop, up the side of a wall) is left
  alone.
- The rim builds up to a height over the ground where it went off (as the test map's does), so craters on craters
  deepen the hole instead of piling up mounds, and a new rim partly fills old holes it lands in.
- The ground round it keeps its own surface (no more paving turned into fill). What's thrown up is what was dug out
  (dirt from under grass, the fill from under a road) with bits of the surface in it: sods of turf, broken asphalt or
  paving.
- Cracks across hard ground (asphalt, concrete, rock) are walked out from the rim like the test map's.
- Checked outside Unity on a flat field, a road and a slope (the shapes come out right, nothing in the air). Not run
  in Unity. A crater dug where the ground's cubes aren't kept (far from you) reads that ground as it was first made.

BUILD 171 (real materials: strength, weight, bullets, dust, looks; craters everywhere)
New files: Matter.cs, Matter.hlsl, Dust.cs, Dust.shader.
- Every cube is now a material, not just a colour: grass on topsoil, topsoil, soil, clay, mud, sand, gravel, snow,
  salt, sandstone, granite, slate, limestone, crystal, asphalt, concrete, pavers, brick, plaster board, wood, steel,
  aluminium, glass, ceramic tile, fabric, plastic, leaves, plant flesh, compacted fill. Each has a real density
  (kg/m3), a real compressive strength (MPa) and how thick a layer of it stops a 5.56 mm rifle round (Matter.cs has
  the table; the sources are in the project's Materials sheet).
- What a blast breaks goes by strength: weak stuff gives way further from the middle than strong. Sand gives way the
  most, then mud and gravel, topsoil and snow, grass, soil, clay, then asphalt and plaster, wood, brick, concrete,
  rock, steel. So grass is weaker than dirt, and dirt weaker than asphalt. (A building's concrete now breaks about
  three quarters as far as before; brick walls a little more than that.)
- Pieces that break off weigh what they're made of (a concrete piece as before; wood one fifth of that; steel three
  times, up to the same cap as before).
- Bullets go through what they can: cube by cube, each costing what that material takes. A rifle round goes through
  a plaster wall and a wooden one, stops in brick, concrete and rock (chipping brick nearly always, concrete half the
  time, granite one time in ten), never marks steel (sparks instead), and breaks a pane of glass on the way. Out the far side it carries on with what it has left.
- Hits throw dust (earth, sand, brick, plaster, concrete) and sparks (steel, rock, gravel), the colour of the material.
- Craters in the open world and the city are now made like the test map's: a bowl, a raised uneven rim of the ground
  from underneath (dirt from under grass, fill from under a road), rays of thrown-out debris, loose bits, the ground
  round it covered in what was thrown out, and cracks running out across hard ground (asphalt, concrete, rock). An
  explosion near the ground makes one; harder ground makes a smaller one (a road about half the size of a field).
- Looks: each material is drawn as what it is, over its own colour: brick courses with mortar, concrete's speckle,
  pores and formwork lines, asphalt's stones, pavers and their joints, wood grain and planks, brushed metal that
  shines, tiles with grout, soil in clumps, grass blades, sand ripples, gravel, rock in layers, speckled granite,
  plaster, fabric weave, glittering snow, cracked salt and clay. It fades out with distance (gone by 45 m) so nothing
  shimmers.
- Not tested in Unity (written and checked here only: the material table and the crater shape were run outside
  Unity). Watch for: the frame rate close to a lot of ground (the looks are a few more sums a pixel), how big
  explosions feel in buildings now, and bullets through walls.

BUILD 170 (ready to export: shaders kept in builds)
New file: ShaderIncluder.cs (editor only).
- The game makes its materials in code, finding its shaders by name. A built game only contains a shader found that
  way if it's on Project Settings > Graphics > Always Included Shaders; otherwise the build draws it pink or not at
  all (and the city falls back to slow meshes). ShaderIncluder adds the game's 12 shaders to that list by itself when
  the editor loads the scripts, and says so in the Console. Nothing of it goes into the built game.
- The first export will take longer than usual (Unity compiles every version of those shaders once).

BUILD 169 (hits only redo what changed)
From the build 168 F9 reports: standing downtown 47 fps (our code 0.5 ms of the frame); smashing through buildings
17 fps, because every hit rebuilt the whole 64-cube block (about 5 a frame): a full scan with a slow lookup for every
empty cube, and all of its collision boxes worked out from scratch.
- After a hit, a building block only redoes the part that was hit: the hit cubes are written into its texture again
  (a cube that was there and isn't any more shows as broken, no lookups), and only the collision boxes that touched
  the hit are worked out again (the cubes they covered, less what the other boxes still cover). Checked: after 200
  random hits on the biggest tower the boxes still cover every solid cube exactly once.
- Blocks' textures stay readable for this (about one more byte of memory per cube of the buildings near you).

BUILD 168 (bubbles capped; blocks prepared off the main thread)
From the build 167 F9 report (zooming across the city): physics fell from 8.5 to 1.7 ms, but the bubbles
themselves took 36 ms a frame (one step 377 ms), and making buildings' blocks 13.6 ms.
- A bubble no longer grows without limit with speed. It covers about three physics steps of travel, at most 4 m
  extra for a body and 3 m for other things (at 100 m/s it was 15 m and thousands of colliders every step).
- A block's box lookup is only made the first time something comes near it, not for every block as it's made.
- Each block's cubes for drawing (the box round what's in it and its bytes) are now prepared on the worker thread
  with its collision boxes; the main thread only copies them into the texture.
- Note: hiding what can't be seen works for the game camera only. The Scene view always draws everything.

BUILD 167 (collision bubbles; hidden blocks not drawn)
- What you can't see isn't drawn. Each building block in view is checked now and then: rays from the camera to its
  corners and middle. If every one is stopped by solid cubes first (this building's walls or another building;
  glass and leaves don't count, you see through those), the block isn't drawn. Inside a building, the floors above
  and below and the rooms behind walls drop out; downtown, towers behind towers do.
- A hidden block still casts its shadow (no popping shadows) and keeps its colliders (nothing changes for physics).
- At most 0.8 ms a frame goes on these checks; nearer blocks are checked more often (every 0.1 s close up, about every
  0.6 s far away), and a block not checked for a second is drawn again (better to draw something extra than to miss
  something after the camera jumps).
- The F9 report shows it as "City: hiding what can't be seen (Cull)".

BUILD 166 (collision bubbles)
New file: CollisionBubbles.cs.
- The city's buildings no longer have colliders of their own (a downtown view had about 382,000, which made physics
  about 8.5 ms a frame). Their collision boxes are kept as numbers, per 64-cube block, with a small lookup grid.
- Every physics step, before anything moves, real colliders are put on just the boxes round whatever can move: one
  bubble round each person (all his parts together), each loose piece, each thrown thing. A bubble covers the thing,
  plus about 1.2 m, plus more the faster it goes. Colliders nothing has wanted for about half a second go back to a
  pool (no making and destroying).
- Rays: bullets, the camera, aiming, blood drops and stains, drips, debris bits, the powers' casts and ground checks
  first walk the cubes along the ray and put colliders where it will hit (through a wall into the next too), then
  ask Unity's physics exactly as before.
- After a hit changes a block, the colliders round everything moving are put back straight away (not next step).
- Safety net: a body part or piece found inside solid cubes is put back out at once (up first), so nothing falls
  out of the map after a lag spike.
- Switch: CityBuildings' "collisionBubbles" (on). Off, buildings made after that get every collider, as in build 165.
- The F9 report shows the bubbles' own cost as CollisionBubbles.FixedUpdate.

BUILD 165 (sparks 40% fewer; cube raycasts ready)
New file: World.cs.
- Sparks: 40% fewer (iron and armour both).
- Collision bubbles plan, step 1 (groundwork, nothing uses it yet, so the game plays exactly as build 164):
  VoxelWorld.Raycast / RaycastAll follow a ray through a breakable object's cubes directly (no colliders), and
  World.Raycast asks both Unity's physics and the cubes and returns the nearest. Next: moving bullets, the camera,
  blood and the rest over to World.Raycast, then taking the city's colliders away.

BUILD 164 (blood runs down walls)
- Blood that hits a wall (or anything steep) now runs down it: a line crawling downhill along the surface, round
  corners and down steps, wandering a little side to side, leaving a streak that thins as it goes. It stops with a
  bead where it runs out, pools on the floor if it reaches one, and drips off if it runs off an edge. Bigger drops
  always run; small ones now and then. Blood landing on or near a run joins it, so a heavy spray makes long runs.
- Up to 6,000 stains now (six instanced draws, was three), since runs are made of many thin marks.

BUILD 163 (fix: whole floor turning red)
- Fixes the floor turning red all over once you moved about. When the ground's blood map follows the camera it copies
  itself across, and that copy went through Unity's Blit, which (here) read nothing: an unbound texture reads as solid
  white, which is "full of blood" everywhere. The copy is now drawn exactly the way the blood splats are drawn into
  the map (a quad through the splat shader, the old map bound by name), so it reads the right map in the same terms.

BUILD 162 (sparks, tougher Stronger; blood start-up fix)
- Fixes the errors at start ("CreateImpl is not allowed to be called from a MonoBehaviour constructor" in BloodFX,
  then NullReferenceExceptions in DrawDecals and BuildDecalBatches): the blood stains' and the sparks' property blocks
  are now made in Awake. Everything from builds 158 to 161 is in here.

BUILD 161 (sparks off iron and armour; Stronger armour much tougher)
New files: Sparks.cs, Spark.shader.
- Sparks: scraping along the ground or a wall (sliding, being dragged, skidding after a fall) throws hot streaks off
  the contact, white-hot cooling to orange and red, skipping once off the floor. More the faster and harder you
  scrape. Density while heavy: more with every Iron level (Neutron Star the most). Regeneration's hardened armour:
  only where the armour is, more the harder it is, and about half as many as iron at most.
- Stronger is far stronger: armour up to 4x (Stronger I, was 2x), 10x (II, was 3.5x), 25x (III, was 5x). Primal's
  regrown limbs come back at 25x. Cuts and bullets go 1/tough as deep and hurt 1/tough as much where the armour is.
- Power tree text updated (Density, Stronger I to III, Primal).

BUILD 160 (limbs coming off pour blood; Unity 6.6 fix)
- Fixes the compile error in HumanGore.cs ("GetInstanceID is obsolete"): the blood's ground check now remembers
  colliders by the collider itself. Everything from build 159 is in here.

BUILD 159 (limbs coming off pour blood)
- A limb coming off (shot through, cut, torn off at the joint, crushed) now empties out like it should: a burst of
  blood both ways from the break (about 110 drops for an arm, more for a leg, some of them big globs, plus a fine
  spray), a splash straight onto the floor under it (a pool of about 200 ml at once), and then both ends gush:
  his side jets out with every heartbeat for about 9 seconds (a weaker flow between beats, just draining once his
  heart stops), the piece pours out for about 5 seconds, leaving a trail as it flies.
- Fast drops stretch into streaks (up to 4 times their length), so jets and spurts read as streams instead of beads,
  and drops are drawn a quarter bigger.

BUILD 158 (wetter, bloodier gore: stains everywhere, pools, blood follows you)
New file: BloodDecal.shader (keep it with the other shaders).
- Blood on the ground now works everywhere. The ground's blood map used to be a fixed 42 m square in the middle of the
  map (the arena), so out in the city or the open world blood hitting the ground left nothing. It now follows the
  camera (shifting what's already painted along with it).
- Blood stains everything else it hits that stands still: walls, building floors, stairs and furniture, rocks,
  trees, stand-ins. Each stain is a ragged splat with little satellite drops, sized by the drop and how fast it hit,
  and never hangs off an edge. Up to about 3,000 stains, drawn in three instanced draws. Stains on cubes that get
  blown away go with them.
- Pools: blood landing where blood already is runs into it, and the pool spreads with how much has run in (a pool is
  about 2 mm deep: 100 ml is about 25 cm across, a litre about 80 cm). A body or a stump lying still also bleeds
  onto the floor beneath it, so a pool grows under him. Pools work on the ground and on building floors.
- Wet look: fresh blood is brighter red and shines like liquid (it mirrors the sky, more when you look along it,
  plus the sun's glint), on the ground and on stains. Stains darken and dull over about 4 minutes.
- More blood: about twice as many drops from every wound (bloodAmount 2.2, was 1), bigger arterial spurts, and a fine
  spray blown out of exit wounds. Up to 2,500 drops in the air at once (was 500), their hits checked together on
  worker threads.

BUILD 157 (city: 8x fewer blocks, collision worked out off the main thread)
From the F9 report (build 156): the processor was the limit (29 ms a frame, the graphics card only 9 ms). Drawing
1,800 separate blocks took 20 ms, 382,000 collision boxes made physics 8.5 ms and building them 5.8 ms, and a tower
arriving made about 1,000 objects in one frame (the 200 ms spikes). Fixes:
- Traced buildings use blocks of 64 cubes a side instead of 32: 8 times fewer objects to draw and to cast shadows,
  and collision boxes merge over bigger areas, so there are far fewer of them. (Everything else keeps 32.)
- A building's collision boxes are worked out on the worker thread while it's made; the main thread only places them.
  After a hit, only the hit block's boxes are worked out again (now with a much faster search).
- A building's block objects are made as they're first drawn, a few a frame, and empty blocks get no object at all.
- A block's cubes are written straight into its texture: no garbage made each time.

BUILD 156 (city timers in the F9 report)
- No change to how anything works. The F9 performance report now times the city's own work separately: making
  buildings' blocks, their collision boxes, choosing what to make, the stand-ins, and the blocks round the camera.
  So the next optimisation goes after what the report shows, not a guess.

BUILD 155 (black loading screen with a progress bar)
- The city's loading screen is now plain black with a progress bar in the middle: no "x / y" count, and nothing of
  the city shows through. The camera draws nothing at all while it loads (so no time goes on drawing half-made
  buildings), and gets its settings back as soon as loading ends. The bar never goes backwards.

BUILD 154 (traced buildings: D3D depth fix)
- Fixes the VoxelTrace shader error on DX11/DX12 ("Interpolation mode for PS input position must be
  linear_noperspective_centroid..."). The passes that promise their depth only goes back from the box face now read
  the pixel position the way D3D requires for that.

BUILD 153 (Teardown-style traced buildings)
City buildings are drawn the way Teardown draws its world. New files: VoxelTrace.shader, VoxelTraceGlass.shader,
VoxelTrace.hlsl (keep all three together with the other shaders).
- No more meshes of faces for buildings. Each block of 32 cubes a side is copied to the graphics card as a 3D texture
  (one byte a cube) and drawn as a single box; every pixel follows its view ray through the cubes until it hits one.
- A building is ready as soon as its cubes are copied, so they come in much faster, and a hole only re-copies the
  block it's in (a tiny upload) instead of re-meshing it.
- Memory per building is about its cubes twice (in memory and on the graphics card) instead of the big meshes.
- Lit like before: the sun and its shadows (traced too), sky fill, ambient occlusion, haze, broken faces darker,
  leaves with little holes. Glass is traced in its own pass after everything solid: you see the rooms through it.
- With the camera inside a block (walking through a building), that block switches to a version drawn from its far
  faces, so the view through it stays covered.
- Gameplay is unchanged: collision, breaking, glass shattering and falling pieces work exactly as before (pieces
  that break off are still ordinary meshes).
- If the new shaders can't be found or 3D textures aren't supported, buildings are meshed as in build 152.

BUILD 152 (solid stand-ins, nearest building first, no mesh leak)
Fixes buildings that sometimes never showed up and let you walk through them. The causes:
- The plain stand-in shown until a building is made in cubes had no collision. Stand-ins are solid now.
- Buildings were drawn in the order they were made, so a far tower made earlier held up the one beside you.
  The nearest is always drawn first now.
- A building's meshes were never freed when it was taken down, so walking around the city leaked memory until
  things stopped loading. They're freed now.
- The memory budget only counted the cubes, but a tower's meshes take about twice as much again. It now counts
  cubes, meshes and collision boxes (measured once a building is made), and the budget is 1500 MB. When it's full,
  the furthest buildings are taken down to make room for the nearest, instead of the nearest never loading.
- Building meshes are kept only on the graphics card, not a second copy in memory too. Vertex colours take 4 bytes
  instead of 16. The first hit on a building no longer allocates a flag for every cube in it.
Next: drawing buildings Teardown-style (cubes in a 3D texture, ray traced on the GPU), so they appear instantly.

BUILD 151 (landmark towers, solid walls, pane glass, city waits to load)
- Not every wall is glass now. Each building has its own share of blank wall: some have none, some a few solid bays,
  some are mostly covered. Shops, mid-rise blocks and houses usually have blank side walls, and every face keeps
  solid ends near its corners. Some towers get a band of coloured cladding up the front.
- Walls differ in thickness: 2 to 4 cubes (40 to 80 cm). Banks get 4, police and fire stations 3.
- Glass is half a cube thick (10 cm), and about 1 building in 10 has full-cube glass.
- Glass breaks as a whole pane: hitting one glass cube shatters the whole connected pane at once into flat shards.
- New landmark tower shapes, after your references: round, twisting (each floor turned a bit more), rotating ovals,
  bundled tubes that stop at different heights, a crown that flares out at the top, offset stacked boxes, and a
  three-winged tower that steps back like the Burj. New crowns: a spire, a stepped pinnacle, roof antennas.
- Curved and diagonal walls get windows all along them (before, their little steps were treated as corners).
- The city waits for its buildings. On start (and after a long jump) the game pauses with "Building the city..."
  until every building near you is fully built. Buildings now build 3 at a time ahead of you (from 125 m out) and
  only appear once complete, so you no longer see the plain stand-in turn into the real thing.
- Damage is local. Breaking a few cubes only checks the area around the hole for loose pieces, instead of the whole
  building every hit, so small damage no longer drops the frame rate. (A cut-off piece bigger than about 40,000
  cubes stays attached.)

BUILD 150 (real buildings: glass, depth, shapes, roles)
Every city building is now built for what it's for, in its own shape and style, with real glass and real depth.
New files: CityFacades.cs (the outside), HumanGlass.shader (glass). CityInteriors.cs is rewritten (the inside, by role).
- What buildings are for (CityMap.Role, from each building's own seed: the map's layout is the same as before):
  offices, apartments, hotels, hospitals, police stations, fire stations, schools, banks, shops, supermarkets,
  restaurants, houses, warehouses and factories. Downtown towers are offices, flats or hotels; the mid-rise blocks
  mix offices and flats with the public buildings; the shop rows have shops, restaurants, supermarkets and the odd
  bank. Every city has at least one hospital, police station, fire station and school (the biggest mid-rises get
  them). Fire stations are at most 3 storeys, schools 4, banks 5, police 6, hospitals 12.
- Inside, by role:
  - Hospital: reception, rows of waiting seats, emergency beds; operating theatres (the table under its lamp,
    monitors, cabinets) on the first floor; wards of beds above (drip stands, screens).
  - Police: the front desk and benches, cells with steel bars off a corridor; offices, an interrogation room and gun
    racks upstairs.
  - Fire station: the fire engines in the garage, one behind each big door; the crew's dormitory, kitchen and
    lounge above.
  - School: classrooms off a corridor, pupils' desks in rows facing the board, the teacher's desk.
  - Bank: counters behind glass, benches; the vault behind (steel walls, gold and cash); offices above.
  - Apartments: a lobby with mailboxes; a corridor with flats off it, each a small home (living room, kitchen,
    bedroom, bathroom).
  - Hotel: a lobby; a corridor of rooms, each with its own bathroom, a bed, nightstands, a wardrobe and a TV.
  - Offices: a lobby; open plan or offices. Supermarket: checkouts, long aisles, glass-fronted fridges. Restaurant:
    tables and chairs, a bar, a kitchen at the back with stoves. Shops, houses, warehouses (racks), factories
    (machines, conveyors) as before or better.
- Shapes (CityMap.Form): a plain block, an L, a U open to the street, a T, a courtyard, cut front corners, a podium
  with a tower set back on it, a tower stepping in every few storeys (terraces with a low wall), a tower tapering as
  it rises. By role: towers get the podiums, steps and tapers; hospitals and hotels the courtyards, Ts and Us.
- Styles (CityMap.Facade): all glass with thin mullions; windows punched in a wall with pilasters, sills and a cornice
  at every floor; long ribbon windows; brick with white sills and lintels, stone corners and a stone base.
- Depth: walls are two cubes thick (40 cm) and floors two cubes thick. The windows sit in the inner cube, so each has
  a 20 cm reveal. Outside the wall in its colour, inside plaster. Floor bands show on the outside.
- Glass is real: see-through, tinted, reflecting the sky more the flatter you look at it, with the sun's glint
  (VoxelWorld draws an object's glass cubes in a second, see-through pass: HumanGlass.shader). You see into the rooms
  from the street and out of them. It's still breakable and still solid to walk into. Glass railings too.
- Details: balconies with glass railings and glass doors (flats, hotels, some shops and houses), striped awnings over
  shop fronts, big glass shop fronts and lobbies on a stone base, a canopy over the door, a step out to the
  pavement, signs over the door in cube letters (HOSPITAL, POLICE, FIRE, SCHOOL, BANK, MARKET, HOTEL, CAFE, SHOP,
  STORE), fire station garage doors with red frames, warehouse roller doors.
- Roofs: flat with a parapet and a cornice; pitched tile roofs on houses (gable ends in the wall colour); factories
  get a sawtooth roof with glass on the steep sides and a striped chimney; hospital helipads have a red cross (or a big
  red cross is painted on the roof); machinery boxes; the stair hut and the lift's machine room as before.
- Plants inside have real leaves (the nature world's: see-through in little squares, nothing collides with them).
- The city's ground and buildings: no more checker or cube-by-cube shading (that stays in the nature world). A smooth
  real surface with broad soft weathering and a fine grain up close (shader flag _HL_City, set by CityBuildings).
- Far away, the stand-ins have each building's real shape (its outline storey by storey) and pitched roofs.
- Stairs checked again with the new two-cube floors: from every floor's surface up both flights to the next, never
  more than one cube at a time, at least 2.8 m of headroom.

BUILD 149 (city interiors: rooms, stairs, lifts, furniture)
Every city building now has an inside, made from its seed together with the rest of it, so no two are alike. All of
it is 20 cm cubes like the rest, and breakable. New file: CityInteriors.cs (called from CityBuildings.Shape.Building,
on the same worker thread).
- Stairs: every building of two storeys or more has a stairwell against its back wall, a switchback: a flight up
  toward the back wall to a landing halfway, then a second flight back up beside it to the next floor. Each step is
  one cube high (20 cm) and two deep (40 cm), the same rise as the ground's terraces. The slabs are open above the
  flights, so there's a full storey of headroom all the way up (checked: at least 2.6 m everywhere on the way, never
  more than one cube up at a time). It goes on up to the roof, into a stair hut with a door out onto the roof.
- Lifts: towers, and anything of 8 storeys or more, have a lift shaft beside the stairs: steel doors on every floor
  (breakable), the empty shaft behind them, open all the way down, and the lift's machine room on the roof. There's
  no lift car yet.
- Rooms: each floor is split by walls with doorways (1 m wide, 2.2 m high), differently on every floor, or left open.
  A way is always kept clear from the street door, and in front of the stairs and the lift.
- What's inside, by district and floor:
  - Towers: a lobby on the ground floor (reception desk facing the way in, plants, benches, a sofa); offices above,
    either open plan (rows of desks with chairs, plants and filing cabinets) or split into offices.
  - Midrise: a lobby or a shop on the ground floor, offices above.
  - Hotels: a lobby, then floors of rooms (bed, nightstand, wardrobe, sometimes a desk and a sofa).
  - Shop rows: a shop on the ground floor (rows of shelves full of goods, a counter by the door), a home on each
    floor above.
  - Houses and the homes above shops: one home a floor (the biggest room the living room with a sofa, a coffee
    table and a bookcase; a kitchen with counters, a sink, a fridge and a table; two bedrooms; the smallest room a
    bathroom with a tub, a toilet and a sink; any more rooms a study or a dining room).
  - Warehouses: tall steel racks in rows with crates on them, more crates on the floor.
- Floors inside have their own colour (carpet, wood, tiles or concrete, by district); inside walls are plaster.
- Helipads move forward a little to stay clear of the stair hut.
- Every building's outside is exactly as before (the inside has its own random numbers from the seed).
- Not yet: no lift car; no doors in the doorways; interior damage isn't remembered (like the rest); a real building
  now has more cubes to draw and more boxes to collide with, so towers take a little longer to go up near you.

BUILD 148 (the city: map, ground, roads, bridges, buildings)
The real world's city, made from a seed: the same city every time. Its first build is the whole layout; detail comes
next (interiors, palms, street lights, parks with paths, traffic).
- On HumanSandbox: City (on: the city; off: the nature world, the simulation), City Seed (1234), City Size (4096 m
  across, ocean included). Make World must be on. In the city the prologue and the biome map (L) are off.
- The map: a mainland along the north (a city strip on its coast, hills and mountains behind), a downtown island,
  a resort island, and a few small keys, in the ocean. M opens the city map: click anywhere to go there.
- The coast: seawalls (concrete straight down into the water, a pink promenade on top with a low wall along the
  edge), white sand beaches, and rocky stretches.
- Roads in 20 cm cubes: streets (two lanes, yellow dashes down the middle) and every third an avenue (four lanes,
  a grass median, white dashed lanes). Sidewalks one cube up, zebra crossings at every junction. A railway along the
  mainland with a station platform. Bridges from downtown to the mainland, and from the resort.
- Districts: downtown towers (16 to 50 storeys, some with helipads), mid-rise offices, colourful shop rows along
  the water, hotels on the resort, houses, warehouses at the port, and the odd park or plaza. Every building has its
  own size, height, colours and window pattern.
- Near you (90 m) each building and bridge piece is put up in breakable cubes: walls with glass windows, a door on
  the street side, a floor slab at every storey, a roof with a low wall, a helipad or machinery on top. Bridges: an
  asphalt deck with lines and railings, rising to 9 m over the water, on pillars. They're drawn a few blocks a frame,
  so a tower takes a few seconds to go up (its stand-in shows meanwhile).
- Everywhere else a stand-in of the same size and colours, so the skyline shows from across the bay. Past the far
  horizon the whole map's land is one coarse mesh, and the ocean goes on to the horizon. The haze is pushed back to
  about 2.6 km in the city.
- New: CityMap.cs (the layout and the ground), CityBuildings.cs (buildings, bridges, the far view), CityAtlas.cs
  (the M map). The ground system (VoxelTerrain, VoxelHorizon) reads the city's ground when the city is on; VoxelWorld
  can draw big objects a few blocks a frame.
- Not yet: damage to a building isn't remembered once you walk away from it (it comes back whole); no stairs inside
  (the floors are there, you can't get up them); the stand-in towers far away are plain boxes with window bands.
- Fixed: HumanHealth could throw an error every physics step when a body had an empty part slot.

BUILD 147 (real jump, calmer walk, settings that do what they say, new pods)
- Pods (story mode), rebuilt to GlowingCube's drawing. No water any more: the subject stands in four glass panes,
  facing out, with a rig on the back wall: air pump at the top with its CO2 pipe out through the roof, the
  emergency air tank under it, a power bank behind the neck and the electric unit at the lower back. On him: the
  headset over his eyes, a separate breathing mask with its hose over his head to the pump, a power line from the
  power bank to the headset, and the electric unit's wires into his back, waist, arms and legs (its shocks are
  how the simulation's pain feels real). Wires and gear have no colliders and hang on his body parts.
  - Scene 2: he wakes with it all on; when the glass breaks he tears it off. No more blue water tint.
  - Scene 5: his headset has slipped up onto his forehead (that's how he gets his glimpse). Subject 16 stands
    in his rig, facing out, until the guards shoot him.
  - Broken pods (Scenes 8 and 14): shards, a tank knocked over, the headset on the floor, wires torn and hanging.
  - The pods along the walls now face the middle of the room.
- Jump: it looked like a cartoon. He took off at 4.6 m/s (over a metre up; a real standing jump is about half a
  metre), and his whole body was popped up in a single frame. Now: a deeper dip with the arms swung back, then his
  legs push for 0.1 s, straightening as they go, while the arms drive up, carrying him to 3.1 m/s (about half a
  metre). Looser in the air (Air Posture 0.35 to 0.25).
- Walking: 1.6 m/s (was 2.6, a power walk) at 1.9 steps a second, strides of about 0.84 m, like a person.
- Steps a second settings now mean exactly that, at full speed (walking and sprinting); going slower he takes a
  few less. Before, a stride limit overruled them, so changing them often did nothing. Walk Max Stride, Run Steps
  Per Extra Speed and Run Min/Max Steps are gone (they were what overruled it).
- New setting: Jump Push Time (section 8).
- Running: a foot only counts as landed near the end of its stride. An early touch was cutting strides short, so
  he took 4.6 steps a second instead of the 3.3 set. And the walking rule "the standing leg is stretched, hurry
  the stepping foot down" no longer runs while running (the back leg is always stretched out running, so it
  hurried every stride).
- Running rhythm: he galloped. One foot left the ground 0.16 s after the other, then a 0.45 s wait, over and
  over (it averaged out to the right steps a second, so the readout hid it). Each foot kept its own timer and
  nothing kept the two half a stride apart, so whatever spacing they started with stayed for ever. Now each
  stride is timed off the other foot: a little shorter or longer until the gaps even out, and a foot can't leave
  the ground until most of half a stride after the other one did. Measured: gaps of 0.27 and 0.31 s at full sprint.
- The steps a second readout counts real steps over the last few (it was averaging the gaps, which a gallop fools).
- On the Human's HumanMotion, the Moving section's title now says those numbers come from Movement Tuning while
  the brain is on (changing them there was being overwritten every frame).
- The tuning file was reset to the new numbers.

BUILD 146 (Movement Tuning: every movement number in one menu)
- New: MovementTuning.cs, and the settings file it makes, Assets/Resources/MovementTuning. Every number the brain
  moves him with is in it, in plain words, with a note on each (hover over the name).
  - Open it: the menu bar at the top of Unity, Stickman > Movement Tuning. It shows in the Inspector.
  - Change numbers while playing: they work straight away, and they stay after you stop (it's a file, so play
    mode doesn't undo it).
  - While playing, the top of it shows what he's doing right now: walking, running, stumbling and so on, his
    speed, his steps a second and stride, and why he last fell.
  - "Reset everything to how it shipped" puts every number back.
  - Sections: 1 Speed, 2 Walking steps, 3 Running steps, 4 Balance, 5 Height and legs, 6 Body lean, 7 Arms,
    8 Jump and landing, 9 Punch.
- The speeds and balance numbers that were on HumanMotion (walk speed, sprint speed, jump speed, upright strength
  and so on) now come from the tuning file while the brain is on. Change them there, not on the Human.
- Story mode is off again (Prologue and Make World unticked): the arena test map.

BUILD 145 (the brain: longer strides, a real run, arms that swing)
- Walking: strides up to about a leg's length (were capped at 0.8 of one), so he takes fewer, longer steps.
- Running is now a real run. Before, only one foot could be in the air at a time, so "running" was very fast
  shuffling. Now each foot pushes off after a short contact (0.2 s jogging down to 0.12 s flat out) and both
  feet are off the ground between steps. About 3 to 3.5 steps a second, with the stride getting longer as he
  goes faster. It starts once you hold Shift and he's going faster than a walk (or he's going over 4.2 m/s).
- Arms: each one swings with the opposite leg, timed from where his feet really are. Walking about 34 degrees
  each way, elbows nearly straight; running a strong pump of about 58 degrees, elbows at a right angle, the hand
  driving up toward the chin going forward and back past the hip going back. The arm muscles work harder
  running. (Before, running arms were bent with almost no swing, so they looked curled up.)
- Arms only go out to the sides when he's actually stumbling (was: whenever his momentum was off at all).
- Each step now lands where his body will be when the foot comes down, not where it was when the foot left the
  ground. Running, a foot is in the air almost half a second, in which time he goes most of a metre: his feet
  were landing under or behind him.

BUILD 144 (the brain: his feet really step now)
- Fixed: walking, he leaned forward like a plank with his legs trailing behind, pushed along by his feet. His feet
  were never coming forward. Two causes, both in how a step was carried out (the decisions were right):
  - A step counted as "landed" the moment the foot touched the ground, and at the start of a step the foot is
    still on the ground it's leaving. Every step ended after about 0.15 s with the foot put back where it was.
    Now it's down when its time is up, or when it touches near where it was going, on the way down.
  - The hidden force carrying his feet tried to keep a stepping foot moving at his body's speed. A stepping foot
    has to move two or three times faster than his body to get in front of him, so it was braking every step.
    The brain now carries each knee and foot at the speed of its own path (HumanBrain.BrainLegs).
  - The foot also lifts early in the step (highest a third of the way through) instead of in the middle, so it
    clears the ground before swinging forward.
- Measured walking: feet land 0.22 m in front of his hips, the stride runs from 0.41 m behind to 0.25 m in front,
  hips stay high, 2.1 m/s.
- Sprinting reaches further per stride (5.7 m/s, steady). His feet still land a little behind his hips on
  average, so it's less natural than the walk.
- Stumbling (shoved, hit), he still brakes and steers with the leg under him, just less. Before, his braking
  switched off completely and a shove could carry him a long way.

BUILD 143 (the brain: no animations, he works out every move live)
- New: HumanBrain.cs. Standing, his body is run by a brain that decides everything live, every physics step,
  from how his body really is. No mocap clips and no stored stride.
  - Balance: it finds his centre of mass and momentum, and the capture point (where he'd have to step to stop).
  - Stepping: each foot is planted or stepping. Moving, he steps at the rate his speed needs, each foot landing
    where it carries him on at the speed you want. Shoved or stopping hard, the foot goes where his momentum is
    really taking him, which is what catches him. Standing, he only shuffles a foot that's out of place or after
    he turns. Each step lands on the real ground under it (steps, slopes).
  - Legs: two-bone IK from the hip to where the foot must be (thigh angle, knee bend), knees following the toes,
    feet flat on the ground, toes up in the swing, pushing off at the back. His hips are only as high as his
    standing leg reaches, so the bob in his walk is his legs.
  - Body: leans into speeding up, back when braking, forward with speed; hips turn with the forward leg,
    shoulders against them; head steady, looking where you look; breathing when still.
  - Arms: swing against whichever leg is actually forward; out to the sides and windmilling when off balance;
    up in the air.
  - Crouch: hips lower, the knees bend by IK, wider stance.
  - Jump: a dip, the legs drive, knees up in the air, then legs reach down for the ground; the landing is soaked
    up in the knees, deeper the harder he lands. Walking off an edge does the same.
  - Punch (F): fist by the chin, the arm reached out by IK to where you aim, shoulders and hips whip into it,
    the lead foot steps in, the other hand guards his face. Hits whatever the fist meets as it lands.
- The mocap clips are off for him (HumanClips isn't put on him any more; the clip files are still there).
- Falling, the ragdoll and its reflexes, getting up, grabbing and the powers are as before.
- To compare with his old movement: on the Human in play mode, HumanMotion > Use Brain (untick).
- HumanMotion > Fall Why: why he last lost his footing (leaning too far, off his feet too long, a hit...), for
  tuning.
- Tested in Unity (steered by code, not the keyboard): standing, walking (2.2 m/s), sprinting (6.5 m/s), a 180
  degree turn into a sprint, stopping, a 2 m/s shove (he steps to catch it), a standing jump (1 m, lands and soaks
  it up), a running jump, turning on the spot and a punch (fist out 0.55 m): no falls, no errors.
- New settings under HumanMotion > Brain: Stance Width, Walk/Run Cadence (steps a second), Walk/Run Lift
  (foot lift), Catch Gain (how much his momentum decides where he steps).

BUILD 142 (no blood flash, no flashbacks; test map)
- Scene 1: the red blood flash crack is gone (the cracks left: the pink tree, the doctors, the jitters, the air
  teleport).
- The two flashbacks (the mother, the bullies) are gone. Flashback.cs is deleted.
- In the scene, on HumanSandbox: Prologue is unticked and Make World is unticked, so Play starts in the arena
  test map with the spawn keys and power menu back, for working on the player. Tick Prologue and Make World
  again for the story.

BUILD 141 (fixes: tripping, dying on contact, weak punches, Enter on the name)
- Tripping over everything, dying the moment you touch someone, and weak punches were one bug. While a move clip
  plays, his arms and legs go on a layer that collides with nothing (layer 30). That was set up once and
  remembered in a static flag. With Enter Play Mode Options on (no domain reload) the flag stayed "done" between
  plays, but Unity puts the layer settings back when play stops. So from the second play on, his animated legs
  scraped the floor every step, his limbs hit other people's at 25 m/s, and his punching arms caught on things.
  Now it asks the physics whether the layer is set, every time, instead of trusting the flag.
- The name tag box (Scene 11): Enter works. The text box was eating the Enter key before it was checked; now it's
  checked first, and the keyboard's Enter (and the number pad's) is also read directly.

BUILD 140 (the whole prologue, rough draft)
- Scene 1 changes:
  - The fake world lasts 3 active minutes: gunshots at 1:00, 2:00, 3:00; flashbacks at 0:40 and 1:40; cracks
    from 0:15, getting more frequent faster.
  - The air teleport goes 90 m up (was 25), with no white flash either way.
  - The blood flash is a blink (0.15 s, was 0.5).
  - The pink tree comes up much more often (it's now the most likely crack), triggers on a smaller turn (90
    degrees) and picks trees further away and wider of centre, and stays pink a little longer (0.7 s).
  - After a flashback he no longer gets launched up: during them he was set to "no control", which also dropped
    his balance, so he sank and then sprang back up. Now only the keys are locked (HumanMotion.inputLocked).
- Scenes 2 to 15 (PrologueStory.cs), a rough draft, all playable start to finish:
  - 2 Waking up: under water in his pod (blue, blurred). F punches the glass; the third punch bursts it.
  - 3 The taser: a few steps out his legs give way. The blurry Man in the Coat walks in and tases him.
  - 4 Arena 1: a bright, plain arena. Subject 16 backs away and only lashes out when cornered. Kill him, or after
    3 minutes with no contact the simulation blows his head off and you win.
  - 5 The glimpse: through his own eyes in his pod, two guards walk up to Subject 16's pod and shoot it.
  - 6 Arena 2: Subject 5, Density at Iron III (5x heavy, steel, punches that throw you 10 m/s). Very tough here:
    not beatable in practice. In Scene 13 he's far less tough.
  - 7 Time stops: when he's nearly dead, time slows to a stop and the robotic voice plays; hard cut.
  - 8 to 10: his pod shattered, three dead guards, the alarm and a red flashing light, the Man in the Coat
    banging on the door. Standing up: "it was the alarm". Getting close to the man: hard cut, his head off.
  - 11 The name tag: E at the desk; the tag is slammed down; type a name (12 characters at most, Enter); "17" is
    rubbed out and the name written in. Saved as PrologueStory.PlayerName (and PlayerPrefs "PlayerName").
  - 12 The ambush: down the corridor, the pods in sight, and the Veteran hits him from behind.
  - 13 The real fight: his punches hit 3 times harder and throw the Veteran 16 m/s (the hidden force). Kill him and
    the gate to the pods opens.
  - 14 The pod hallway: black, then he comes round, blurred, every pod smashed, distant destruction.
  - 15 The city at night: the giant smashing buildings, planes shooting it, it runs; police cars; Bone Guy shot at,
    takes an officer's head, gets mowed down; cars thrown. Then THE GAME STARTS.
  - Dying (every scene except Arena 2): time slows for 2 s, stops for 1.5 s with a faint alarm, the scene starts
    again with him fresh.
  - His thoughts show in small text at the bottom of the screen.
  - Sounds (optional, Assets/Resources/Sounds): Alarm, RoboticVoice, GlassBreak, Taser, Slam, Distant; the guards
    and police use Gunshot3.
  - F5 skips to the next scene (Scene 1 included).
- Other changes it needed: HumanSandbox.RespawnPlayer (a fresh him at a place, leaving everyone else);
  PowerBehaviour.SurgeForce/SurgeKnock (Scene 13's punches); HumanMotion.FaceTowards, inputLocked; someone not
  controlled by you no longer turns to face where your camera looks when they punch.

BUILD 139 (Scene 1: the cracks and the flashbacks)
- Gunshot 3 is less muffled: the high end is cut much higher (2800 Hz, was 1200) and there's less echo. Still a
  touch underwater, still louder than your original.
- The Cracks (PrologueCracks.cs): from 25 active seconds the fake world glitches, more and more often the longer he
  plays (about every 35 seconds at first, every 7 by 5:00), only while the clock runs:
  - Missing texture: the next time he turns round, a tree in front of him goes plain pink for half a second.
  - Doctors' voices: faint and muffled. Put recordings in Assets/Resources/Sounds/Doctors (any number; one is
    picked at random each time). Until then a note shows at the top of the screen instead.
  - Jitters: a few short freezes in a row and a camera jolt.
  - Red: half a second of red sky, red light, red ground and trees, him covered in blood and blood on the screen.
  - Air teleport: a white flash, he's 25 m up and falling; 1.5 s later another flash and he's back exactly where and
    how he was (pose, speed, camera), on his feet, not hurt. Twice at most, a minute apart, never before 0:45.
- The flashbacks (Flashback.cs): his mother at 1:10 active time, the bullies at 2:40 (Inspector: Mother At,
  Bullies At). 5 seconds each, first person at a small kid's height, slowed right down, dark, hard cuts in and out.
  The mouse looks round; in the first one WASD takes slow steps. The clock stops while they play.
  - His mother: a small dark room with one flickering bulb, her hanging from the ceiling, a knocked-over chair.
  - The bullies: a bare grey room, three of them round him punching (the punch clips); each hit jolts the view and
    flashes red, and after the second he's knocked to the floor looking up at them.
- F8 (restart Scene 1) also resets the cracks and the flashbacks.

BUILD 138 (the gunshot sounds)
- Your gunshot is in: Assets/Resources/Sounds/Gunshot1, Gunshot2 and Gunshot3 (.wav), made from your sound.
  - All three sound faint and underwater (he's unconscious, under water in his capsule): the high end cut away,
    a dark, short echo like water and glass, a slow wobble in loudness, and a little extra low thump.
  - The first is the quietest (about a fifth as loud as your original) and the most muffled; the second about half
    as loud; the third louder than your original (about 1.3 times), and the least muffled.
  - Prologue.cs plays these exactly as they are. (A single file named Gunshot still works too: then the loudness and
    muffle are put on as it plays.)

BUILD 137 (no meteors, sandbox keys off in the prologue)
- Meteors are gone: Meteors.cs is deleted and P does nothing. (Density's meteor landing is its own thing and stays.)
- While the prologue runs (Prologue ticked on HumanSandbox, the open world):
  - the spawn keys are off: R respawn, 7 practice dummy, 9 blueprint;
  - the power menu is off: no power picker at the start, no T tree, no F4, no O test points. He has no power he
    knows of, so F throws the plain punch.
  Untick Prologue on HumanSandbox and they all come back.

BUILD 136 (Scene 1 timer and gunshots, no weapons or crates, Iron knockback)
- Weapons and crates are gone from the game: HumanWeapon.cs, WeaponModels.cs and HumanCrate.cs are deleted, and
  everything that used them (the sandbox keys 6 and 8, bullets, blasts, punches and every power) no longer does.
  The F1 help text is updated. Grabbing with G or the mouse still works on him and on anything loose.
  - Ooze's Seep I upgrade only let him flow through crates, so it does nothing for now (its tree text says so).
  - Power tree texts that mentioned crates were reworded.
- The prologue has begun (Prologue.cs, added by HumanSandbox in the open world; untick Prologue on HumanSandbox to
  turn it off):
  - Active time: the clock only runs while you play. No key, mouse button or mouse movement for 5 seconds and it
    stops until you do something again. The power tree being open stops it too.
  - Three gunshots at set active times: 1:40, 3:20 and 5:00 (Inspector: Gunshot At). Standing still for 3 seconds
    in the last 10 seconds before the next one is due fires it early.
  - Each is louder than the last, muffled less each time; the third is at normal volume with a faint muffle still
    on it, and wakes him: the screen fades to black (Scene 2 comes next).
  - Sound: drop your gunshot in Assets/Resources/Sounds named Gunshot (or Gunshot1, Gunshot2, Gunshot3). With no
    sound there, a small note shows at the top of the screen instead.
  - Test keys: F6 shows the clock, F7 adds 30 seconds, F8 starts Scene 1 again.
- Density: a heavy punch now throws people back, further with every Iron level: 3 m/s heavy, 6 at Iron I, 10 at
  Iron II, 16 at Iron III (half as much again in Neutron Star). From Iron I it also knocks them down. Tree text for
  Iron I and Iron III updated.

BUILD 135 (falling, deeper crouch, living ragdoll)
- Jerks jumping and going downhill, three causes:
  - Pressing Space again mid-jump let a second, physics-only jump through (no animation): a jolt. Presses during a
    mocap jump are now ignored until he has landed.
  - Landing sooner than the recording (downhill, onto something) jumped the clip straight to its landing frame. It
    now hurries there (4 times speed) instead.
  - Walking or running downhill he fell off every terrace step and thumped onto the next. Drops of up to half a
    metre are now stepped down.
- Punches a little slower: 1.25 times the recording (was 1.45).
- Crouching is lower: CrouchWalk and CrouchIdle remade with the hips 12 to 17 cm lower and the knees bent further
  (mocap.py --lower), so it reads as a real crouch.
- Falling: still in the air after a jump's in-the-air pose (a jump off something high), or a third of a second
  after walking off an edge, he goes into a new Fall clip: arms wheeling out and up, legs pedalling.
- Falling too fast (8.5 m/s, about a 3.5 m drop; Inspector: HumanMotion > fallRagdollSpeed) he loses it and goes
  to the ragdoll in mid-air.
- The ragdoll is alive now, Red Dead style, instead of looking dead:
  - in the air, high up: arms wheel and legs pedal, head up;
  - close to the ground: arms thrown out to catch himself (as before);
  - tumbling along the ground: forearms up round his head, knees drawn up;
  - stopped and hurt: writhes (as before), then gets up;
  - more tension in his muscles while he's down (0.06 to 0.35, was 0.04 to 0.2).
  Dead, none of that: the plain ragdoll, as before.

BUILD 134 (ragdoll clips, harder punches)
- He's a ragdoll again while clips play (as in build 127): every part is a real physics body sent where the clip has
  it each step, instead of being frozen in place (kinematic). Walls and the ground push back, his arms and head
  follow the pose a little loosely so they swing and carry weight, and a real hit knocks him out of the clip and
  into the full ragdoll.
- Getting stuck: the real cause. The wall check (a capsule swept the way he's going) treated anything it already
  overlapped as a wall straight ahead, whichever way he tried to go, so once he was touching a step, tree or rock
  every direction was blocked. Things it already overlaps are now skipped (his body's own collisions push him out).
- Jumps are quicker: the clips were re-cut so he leaves the ground about 0.2 s after Space (was 0.5 to 0.7 s), and
  the landing is shorter. Landing from a jump you can jump again straight away (before, Space during a landing
  gave a jump with no jump animation, which looked like it didn't work).
- Punches are faster and harder: re-cut so the fist lands about 0.15 s after F (was 0.3 s), played 1.45 times as
  fast as recorded, his chest and arms turn 30% further into the punch than the boxer did, and he drives a step
  in (2.2 m/s) just before it lands. The hit window was widened to match.

BUILD 133 (mocap crouch and punches)
- Crouching (Ctrl or C) now uses motion capture too: CrouchIdle standing still (a low, ready crouch) and CrouchWalk
  moving (a hunched creep, about 1 m/s, the speed it was recorded at). Jumping from a crouch works.
- Punches (F) are motion-captured boxing punches: Straight, Hook and Uppercut, for each hand (6 clips). F still
  takes turns left and right; each time it picks one of that hand's three (never the same one twice in a row).
  He turns to face where you aim, then throws it.
  - Standing still, his whole body punches (the boxer's footwork too).
  - Walking, running or crouching, only his chest, head and arms punch: his legs keep going.
  - Starting to walk in the middle of a punch: the punch carries on over his upper body.
  - It hits whatever the fist meets around the moment the recording's punch landed, with the same force, dust,
    craters and power effects as before (Density, Giant's Micro Punch, and so on).
  - If he can't play a clip (in the air, a power posing him, J switched off), F throws the old punch.
- Elastic's rubber punch is unchanged.
- The clips come from the CMU motion-capture library (boxing: 14_01, 14_02, 15_13; creeping: 77_15, 17_03).
- mocap.py --punch (or --punch L / --punch R) makes a punch clip: it finds the moment the fist lands and turns the
  clip so the fist lands straight ahead of him.

BUILD 132 (mocap walk, run, jump)
- He now walks, runs and jumps with real motion-capture clips, all the time, not only when you press K:
  WASD plays Walk, Shift plays Run, Space plays a jump that fits what he's doing: JumpStand (standing still),
  JumpWalk (walking) or JumpRun (running). Switching walk to run keeps his stride going; letting go of the keys,
  he eases back to standing in a fifth of a second and his own balance takes over.
- Speeds follow the clips, so his feet don't slide: walking is about 1.4 m/s and running about 3.6 m/s (they were
  2.6 and 7). The clip also slows down while he speeds up from a stop.
- Jumps: the clip plays its crouch, then launches him at the exact moment the recording left the ground. In the
  air it holds the in-the-air pose for as long as he's up (a long fall holds it), and lands when his feet touch.
- Still no physics during a clip: a hit, blast or push drops him into the ragdoll mid-step, as before.
- J switches the mocap moves off (his old procedural walk) and back on. Crouching, powers that pose him (Speed's
  sprint, flying) and getting knocked down all use his old moves, as before.
- The 5 clips come from the CMU motion-capture library (free to use), turned into clips by mocap.py:
  Walk 07_01, Run 09_01, JumpStand 16_01, JumpWalk 133_04, JumpRun 127_25. They replace the video-made Walk.txt.
- mocap.py now also reads .bvh motion-capture files (python mocap.py walk.bvh --loop), not just videos.
- Clip files can now hold "stride" (speed in leg lengths a second), "takeoff" and "land" (a jump's air time).

BUILD 131 (looping clips)
- Clips made with mocap.py --loop (walks, runs, idles) repeat until K stops them: the last frame runs into the first.
  WASD moves him while it plays, so a walk clip walks him about.
- Walk.txt: a walk made from a sample video (a woman walking past, side on): one full stride (two steps), 1.27 s,
  cut where it joins up best and eased into the start.
- mocap.py --loop: finds the two frames at least 0.8 s apart where the pose matches best, cuts the clip there and
  eases the last fifth of a second into the first pose.

BUILD 130 (clips stop at walls)
- In a clip you could walk through walls (kinematic bodies don't collide with anything solid). Now before he moves,
  a body-sized capsule from knee height to his shoulders is swept the way he's going: a wall, rock, tree or building
  in the way stops him, and he slides along it. Low things (under his knees) he still steps over, and loose things
  (crates, weapons) he shoves aside.

BUILD 129 (clip fix)
- Build 128's clips froze him solid (and WASD did nothing): the step that lays out the pose skipped any part that was
  kinematic, and in 128 a clip makes every part kinematic, so nothing was ever moved. It now moves them.

BUILD 128 (clips with no physics)
- While a clip plays there's no physics on him at all: every part is kinematic and put exactly where the clip has
  it each physics step (his hips where he's facing, his lowest foot on the ground, WASD still moving him). You see
  the clip exactly as recorded.
- Anything that hits or pushes him turns the ragdoll straight back on, moving exactly as the clip was moving him at
  that moment, and then the hit lands: damage of any kind, being knocked down, explosions, shockwaves, weapons,
  punches, shoves (5), powers' pushes. (Everything that shoves a body calls CorpseFreeze.Wake first; that now also
  lets go of a body a clip is holding: HumanMotion.Unpin.) Light bumps that don't hurt him don't stop it.
- When a clip ends, the same: the ragdoll and his balance take over at the speed he was moving.

BUILD 127 (mocap clips)
- Recorded animations from your own videos. mocap.py (comes separately, run it in PyCharm) turns a video of you
  moving into a clip; put the clip's .txt in Assets/Resources/Clips. In the game: K plays the chosen clip (K again
  stops it), Shift+K picks the next one (its name shows at the bottom of the screen).
- While a clip plays he's animated the way Speed's sprint is: every physics step each part is turned exactly as in
  the clip, laid out from his hips with his lowest foot on the ground, and given the velocity that gets it there. So
  he's still real physics bodies, and WASD still moves him about. Anything that hits him drops him straight back
  into the ragdoll, mid-move (like GTA). It eases in over a quarter of a second from however he was standing; when it
  ends his own balance takes over again. He has to be standing to start one.
- A clip holds, for each frame and each of 14 parts (not the hands: they follow the forearms), the way the part
  points and the axis its joint bends round (for the hips, chest and head, their up and their right). Each part is
  turned from its standing pose to that, so the clip works whatever his size and proportions.
- HumanMotion: clipOn and clipHip (the clip's hips, on top of where he faces); while a clip plays it doesn't pose
  him itself, and his hip height comes from the clip's pose (crouches and kneels work).
- Tennis.txt is a test clip made from a sample video (a tennis serve), so there's something to try straight away.

mocap.py
    pip install mediapipe opencv-python numpy        (once)
    python mocap.py punch.mp4                         -> punch.txt and punch_preview.mp4 next to the video
    python mocap.py my_videos_folder                  every video in a folder
    options: --name Punch, --start 1.5 --end 4 (seconds), --mirror (swap left and right), --smooth 2.5 (more smoothing)
  The first run downloads MediaPipe's pose model (about 30 MB) next to the script. Check the _preview.mp4 first: the
  video with what it found drawn on it, and beside it the stick figure made from the clip.
  Filming: whole body in frame all the time, phone still and level, good light, tight clothes, one person.

BUILD 126 (meteors)
- P: a meteor strike where you're aiming (up to 400 m away; aiming at the sky, it lands 80 m ahead). Shift+P: a
  shower of 10 smaller ones over 3 or 4 seconds, scattered up to 45 m round that spot.
- It comes in steeply from 320 m up, from a random side, at 160 m/s (about 2 seconds): a fireball with a long streak
  of fire behind it, shedding sparks and a thick smoke trail you can see across the sky.
- Where it lands: a crater about 12 m across and 6 m deep blown out of whatever is there (the ground, trees, rocks,
  buildings, the arena floor) with a wider, shallower bowl round it; everyone within about 14 m hurt like an
  explosion (close by, blown apart); a shockwave racing out 30 m that throws people and loose things as it reaches
  them; a flash; molten embers and chunks of ground (in the ground's own colour) thrown out; a column of smoke; a
  big camera shake. Smaller ones in a shower do all of it smaller.
- The meteorite is left in the bottom of its crater, charred black with its cracks still glowing. It's a voxel
  object like any rock: you can blow it apart. The 10 most recent are kept.
- The flying rock is drawn straight from a small mesh; the embers and smoke are data only (no GameObjects, no
  colliders, 900 at most), drawn in 5 instanced draws. Up to 14 meteors in the air at once.
- The testing upgrade point moved from P to O.

BUILD 125 (lighter world)
- Far ground is drawn with bigger cubes: 20 cm close (out to 48 m, or as far as the grass grows if that's further),
  40 cm for the next three columns, 80 cm beyond. That's about a quarter, then a fifteenth, of the triangles (checked
  on a test hill: 37,000 down to 9,600 and 2,500 per chunk). As you walk, chunks are made again at their new size
  on the job threads, nearest first, keeping their old look until the new one is ready. It doesn't flick back and
  forth when you stand on the line between two columns.
- No gaps where coarse ground meets fine ground: every chunk draws its own sides, so where the two don't line up
  you see a small step, never sky through a slit (checked by firing thousands of test rays at the seams). Close
  chunks get about 5% more triangles from this, far fewer than the far ground saves.
- Trees, rocks, bushes, logs and buildings only have colliders within about 2 columns of you (32 m or more all
  round). Further off they're only drawn: bullets and thrown things pass through them out there. They get their
  colliders as you come near, a millisecond or two's worth a frame, the nearest first. This was most of the
  19,000 colliders in the world.
- Shadows: High and Ultra use one fewer shadow layer (each layer draws every tree and hill again), Ultra's shadows
  reach 100 m instead of 120 m. Only the ground within 3 columns of you casts hill shadows, and never ground that's
  all under the land. Small things (bushes, mushrooms, small rocks, under about a metre) cast no shadow, and nor do
  the merged far-off plants.

BUILD 124 (faster)
- Big hits no longer freeze the game. The blood and bruising soaked into him round a big wound went through every
  little paint cell in a box round it (hundreds of thousands on the chest) doing vector maths on each. It now only
  visits the cells inside the wound's ball, row by row, with plain numbers (the same result, checked). Mid-sized
  carves go to the fast job sooner too.
- Blood drops: a landed drop is put on a spare list and reused straight away (it used to hunt through all 500 drops
  for a free one, for every drop thrown).
- Explosions reuse their lists instead of making new ones every time, and breaking a tree or a wall reuses its
  search buffer.
- Drawing: trees, rocks, bushes, logs, buildings, the arena floor and walls all share the ground's material now, with
  no settings of their own per object, and the shader keeps all its material settings in one block. That lets
  Unity's SRP Batcher draw them all without setting each one up again (it's switched on in the settings too). Trees
  still sway: how high the sway starts is now in the tree's own mesh instead of a setting on each tree.
- The text in the top left is put together 5 times a second instead of 2 or 3 times every frame (less garbage).
- The F9 report measures more: each step of a big hit and of an explosion on its own (carving the hole, the blood
  soaked in, the drops, the limb breaking, the damage, trees and buildings breaking, digging the ground, pushing
  what's near), and Unity's own time for the editor, culling, the SRP Batcher, waiting for the frame limit, and
  objects being made and removed. If the editor itself is eating the frame, the notes say so.

BUILD 123
- The biome atlas: L opens a map of the world round you (8 km across, north up, you the red dot), every biome in
  its colour, and a list of all 24 with how far the nearest one is (rare ones marked *). Click a biome in the list
  to go to the nearest one, or click anywhere on the map to go there (hover to see what's there). You land on firm,
  dry, gentle ground; the ground there is made on the spot. The game pauses while it's open; L or Esc closes it.
  (BiomeAtlas.cs, open world only)

BUILD 122 (biomes)
- 24 biomes, from the climate (temperature, humidity, how far inland, erosion, and a "weirdness" for the rare ones),
  so they always come in a sensible order: frozen, cold, temperate, warm, hot. A hot biome never touches a cold one;
  there's always temperate country between (checked on many worlds).
  - Frozen: Snowfields, Snowy taiga, Snowy peaks, and rare: Titan Peaks (snow mountains up to about 640 m)
  - Cold: Tundra, Taiga, Old-growth taiga (giant spruces)
  - Temperate: Meadow (flowers), Forest, Swamp, Rocky peaks, and rare: Cherry grove, Bluewood (tall slender trees
    with teal-blue leaves on mossy hills)
  - Warm: Savanna (acacias, golden grass), Woodland (autumn colours and birches), Jungle (giant trees with buttress
    roots and hanging vines, palms)
  - Hot: Desert (dunes, cacti), Badlands canyon (the layered canyons, waterfalls), Mesa (the same, higher), and rare:
    Salt Flats (a white crust dead flat to the horizon, mirror pools)
  - Coast and sea: Ocean, Beach, Tropical beach (white sand, palms), and rare: the Spire Sea (stone needles 20-60 m
    high rising out of the ocean, green on top)
- Each biome has its own ground, trees, grass colour and flowers. Lakes and rivers in the frozen lands are ice you
  can walk on. The far horizon shows each biome's woods in their colours.
- Caves: bigger caverns the deeper you go, stone pillars standing in them, thin twisting tunnels, ravines (slits
  20-30 m deep, open to the sky), dripstone hanging from the ceilings and rising from the floors, moss on the cave
  floors under the wet lands, deepslate deep down, and glowing crystals (and whole crystal grottos) down there.
- You start in a friendly biome (forest, meadow, woodland, cherry grove, savanna, taiga or Bluewood).

BUILD 121
- Everything appears with the ground, as far as you can see: trees, rocks, bushes, logs and buildings. Each column's
  plants are made on worker threads (not the main one), and its ground, water and buildings stay hidden until
  they're ready, then all of it shows in the same frame (out at the edge of the view, in the haze).
- Past the detail distance a column's plants are one merged mesh at twice the cube size (the same trees in the same
  places, one draw for the lot). Within it they're the real voxel objects you can chop and blow up, made from the very
  same cubes, a few milliseconds a frame, hidden until they're all done, then swapped in at once.
- Detail distance (F2) now means how far the plants are the real, breakable ones.

BUILD 120
- Villages appear with the ground: a building's patch of ground is made already flat (it used to show as a hill and
  then get cut flat), and a column's buildings go up the moment its ground is made, however far off (they used to wait
  in line behind every tree and rock, one a frame, and only within the detail distance).
- Trees, rocks and bushes are put up for up to 3 ms a frame (not one a frame), so they catch up with the ground fast.

BUILD 119 (lighter)
- It starts on High at 60 fps (the frame limit used to default to VSync, which on a fast screen draws 144 or more
  frames a second flat out). Ultra is still there in F2. The settings start fresh once.
- Shadows: one cascade fewer on Medium and High (each cascade draws every tree and rock over again).
- Sun rays: worked out only when you look toward the sun (where they show), and with one plain look at the shadow
  map per point instead of the soft filter: most of the screen costs nothing for them now.
- Trees are made about three times faster (the leaf clumps only look up noise near their edges).
- Grass and flowers are placed from a grid of the land made once per column, not by working the land out three
  or four times for every tuft: about eight times less work as you walk into new ground.

BUILD 118
- A new world every time you press Play (untick New World Each Time on HumanSandbox to keep World Seed). The seed
  shows on screen next to the build number and in the console, so a world you like can be had again.
- Biomes, each a kilometre or more across, blending into each other:
  - Temperate: the hills and woods, now with crags of rock and mountains that rise to sharp ridged peaks.
  - Canyon desert: a 46 m plateau of red, orange and cream rock in bands, cut by the rivers into deep stepped canyons
    (cliffs and ledges), with buttes standing in them; sand on the flat tops; saguaro cacti, acacias, dead trees and
    dry bushes, no grass. High rivers run across the plateau and pour over the canyon rim as waterfalls (up to 45 m),
    cascading down the ledges into the river below.
  - Alpine: huge jagged mountains (past 200 m) with snow and bare rock faces, green valleys, pines (snow on the high
    ones) and boulders.
- Trees made in code, every one different: bent trunks forking into branches that fork again, clumps of leaves on the
  ends, roots, and each its own shade. Broadleaf, oak, autumn, birch (one to three stems), pine (tiers of drooping
  branches), and the desert's kinds. Leaves don't collide (walk through the crowns and bushes) and are see-through in
  little square holes, like Minecraft's, with the inside of the crown showing through.
- Density's Neutron Star caves the ground in under him again, and Giant's steps press footprints into the world's
  ground from 2x (cracking it round them from 3.5x). (Both used to look for the ground and hit their own body.)
- Grass tilts as a whole tuft (it used to stretch, and blow up huge when stepped in). Distant water no longer shows
  stripes (the small waves fade out with distance), and the near and far lakes no longer draw over each other.
- Fixes: the motion vector pass (TAA) uses URP's own names; errors when a grabbed part is destroyed, when a punch
  hits the ground's mesh, and when a held thing's rotation is bad; flowers after stopping and starting play.
- A little faster: rays look at 6 points (not 10), water from a 2 m grid, the grass no longer works out a height for
  every column every frame, and trees have no colliders in their leaves.

BUILD 117
- Time of day (F2): morning, day (the look from before), golden hour, dusk, night, or a cycle through them all (about
  20 minutes a day, the night going three times as fast). Each has its own sun (low and orange at golden hour, red at
  dusk), sky, fill light and haze. At night the moon lights the world (and casts the shadows), the sky is full of
  twinkling stars and the faint band of the galaxy, the moon has its seas and a halo, and the clouds go dark.
- Mist and sun rays (F2): low mist lies in the valleys and over the water, thickest at dawn and dusk, drifting slowly;
  with shadows on, the sun's rays show in the air as shafts through the trees (strongest with the sun low and when you
  look toward it).
- Water: lakes and rivers (the water line is at -1 m). Clear turquoise in the shallows,
  deep blue-green further out, the sky reflected off it, small waves, the sun or moon glinting off them, soft shores
  with a lapping line of foam. Rivers wind through the land joining the lakes; there's always water near the start.
  Only lakes and rivers fill: a hole you dig below the water line stays dry.
- More colour in the land: sandy shores, mud under deep water, patches of dry golden grass, flower meadows (white,
  yellow, purple and red), dirt paths through the villages, fallen logs, mushrooms and big boulders.
- More trees: birch groves (and birches by the water), autumn woods (orange, red, yellow), big oaks out in the open.
  Every tree's crown, the pines and the bushes sway in the wind (the trunk stays put), and the grass parts round
  anyone walking (or lying) in it.
- The ground's cubes have soft dark corners where they meet, baked in (off on MAX LOW).
- Far horizon (F2): past the real ground, cheap low-detail land out to 250 or 400 m, with its lakes and its woods
  (darker green), so from a hilltop the land rolls on into the haze. (VoxelHorizon.cs)
- Anti-aliasing: TAA with sharpening (Ultra's default now): the smoothest, and it calms the shimmer of grass and far
  cubes. The shader has a motion vector pass, so a stickman flying past doesn't smear.
- Depth of field (F2, Ultra): the far distance goes a touch soft. Colour (F2): Natural, Warm, Vivid or Moody.
- The F2 menu is two columns now. Its settings are saved under new names, so it starts on Ultra once more.

BUILD 115
- The ground is back to how it was in build 113, with the little outlines where cubes meet (and the arena-style metre
  checker on the hills again). The build 114 changes to the ground are gone; the wind in the grass, the cloud shadows,
  his rim light, the high streaks in the sky and the split toning stay.
- Colour: the world's colours are richer (grass greener and a touch less yellow, earth browner, nothing washed out),
  and the grass tufts match.
- Far away is no longer white: the sky is a deeper blue and the horizon and haze a clear blue (not near white). Near
  and middle distance stay clear and full of colour; further things turn a little bluer first, and the haze only
  really comes in toward the edge of what's made, where it still hides it completely. It's a little warmer toward
  the sun, less than before.
- Post effects: more contrast and saturation, less exposure (it was washing everything out).
- MAX LOW: as before (plain).

BUILD 114
- Grass sways in the wind: the tops lean with the breeze, with a flutter, and slow gusts roll across the land in waves.
- Cloud shadows: big soft patches drift over the land (and him, and everything), with the wind.
- The hills look natural: no more metre checker on them (that's only for the arena's concrete floor now), broader and
  stronger soft patches of lighter and darker ground, drier yellower patches in the grass, and the per-cube shading
  only up close (it fades out further away so the ground never shimmers). The faint cube edge lines from build 113
  are gone (they made the ground look tiled).
- Him: a soft rim of sky light round his shaded edges, so he stands out from what's behind him.
- Sky: high thin streaks far above the clouds (mares' tails), in the clear parts.
- Post effects: cool shadows and warm highlights (split toning).
- All of it is off on MAX LOW.

BUILD 113
- Prettier shaders (HumanLowPoly, HumanSky), all cheap per-pixel touches:
  - The world's cubes: each 20 cm cube has a shade of its own, broad soft patches of lighter and darker run across the
    land (so big hills and fields never look flat), and tops catch a little more light.
  - Shade: shadows pick up the cool blue of the sky (warm sun, cool shade), and the world's faces seen edge on get a
    soft sheen of sky.
  - Haze: thicker low down in the valleys, thinner up high, and toward the sun it glows warm with its light.
  - Sky: soft drifting clouds, grey-blue underneath, white on top, with bright edges toward the sun, thinning into the
    haze at the horizon (they hide the sun's disc when they pass over it); the horizon glows warm toward the sun, the
    same way the haze does, so the far hills still melt into it.
- Graphics settings (F2): a fifth preset, MAX LOW. Every setting at its very lowest (48 m view, 32 m detail, no
  shadows, no AO, no anti-aliasing, 50% render scale, no post effects, no grass), and on top of that the shaders'
  extra touches are off (no clouds, no cube shading, plain haze) and the picture skips HDR. Setting everything to the
  lowest by hand counts as MAX LOW too. The frame limit isn't touched (as with the other presets).

BUILD 112
- The world's ground is cubes now: the same 20 cm cubes as the trees, rocks and buildings (it was smooth half-metre
  facets). Each cube is grass, dirt, rock, cave rock or snow. Faces are merged into the biggest flat rectangles of one
  kind of ground, like the walls. Holes are remembered as holes (not as cubes), so ground you've dug into comes back
  as you left it without keeping it all in memory; only the chunks right round you keep their cubes. The deep chunks
  (all underground) are only made within 2 chunks of you.
- Tall grass is cubes too: one green cube a tuft, standing on the grass.
- Dust and bits knocked off anything are its colour now: craters (Density, Giant, every shockwave) throw up the
  colour of the ground they're in, and a punch's dust is the colour of what it hit (ground, wall, tree, rock, the
  arena floor); in the air, it stays pale grey. Dust settles on the ground where it was made (it used to fall to the
  arena floor's height, under the hills).

BUILD 111
- Fix: builds 109 and 110 didn't compile in Unity 6.6. The world's collider baking used a mesh's instance number,
  which Unity 6.6 no longer allows (it's an EntityId now). Nothing else changed.

BUILD 110
- Blueprints (VoxelBlueprint.cs, see BLUEPRINTS above): buildings made from 3D models by voxelize.py, read from
  Assets/Resources/Blueprints and built as breakable voxel objects. 9 builds the next one where you aim, facing you,
  on a pad cut flat into the hill with a stone footing under it. TestHouse.bytes is a sample to try it with.
- VoxelTerrain: ClearBox, a flat-sided cut (for the building pads).

BUILD 109
- The open world (VoxelTerrain.cs, see THE WORLD above). Ground: half-metre voxels in 16 m chunks, drawn as flat
  low poly facets (grass, dirt, rock, cave rock, snow by height, slope and depth), made 6 chunks out round you on the
  job threads (Burst), nearest first, dropped 8 chunks out. Colliders are each chunk's own surface, baked on the job
  threads. All-solid and all-air chunks keep nothing. Dug chunks are kept and come back as you left them.
- Breaking it: VoxelWorld.Blast (explosions, shockwaves at walls, the Density and Giant hits) carves the ground too;
  craters (PowerWave, Giant's footprints and falls, Density's landings and Neutron Star) dig into it like the arena
  floor; bullets chip it; anything heavy slamming into it digs a crater. Clods of earth fly out.
- Trees, pines, rocks and bushes are VoxelWorld objects, now with a colour per cube (bark, leaves, greys), built one a
  frame, up to 5 chunks out. Grass tufts are drawn instanced (one draw per chunk, up to 40 m), and go where the
  ground is blown away.
- Distance haze in the low poly shader (fades far things into the sky colour).
- Swarm: the minis' map follows you round the world and sits on the hills; the cloud's 30 m ceiling is over the
  ground under it now, not the arena floor.
- 7 puts a dummy where you aim on the hills (it used to put it no lower than the arena floor).
- Not yet in the world: floor blood only shows near the start (it's a 40 m map round the middle); very far out
  (several km) things will start to jitter (no floating origin yet).

BUILD 108
- Swarm, Hive: the minis find their way. They keep a coarse map of the arena (half-metre squares, solid or open at
  their height, only things that don't move), built a bit each physics step and kept up to date, so broken walls
  open up. When a wall is between a mini and its target, it follows the map round (the shortest way, cutting
  straight to the furthest point along it that it can see) and doesn't try to strike until it can see them.
- Swarm, Hive: a mini that wants to move but hasn't for 0.3 s (in a crater, on a lip, wedged) takes a big hop out the
  way it wants to go.
- Swarm, Hive: whoever you go for (a punch at them, or a hit), every mini goes for them too, for 10 s after your last
  go at them (or until they're dead).

BUILD 107
- Swarm, Hive: lasts until you press X again (or all the minis are popped). The 20 s cooldown starts when it ends.
- Swarm, Hive: ten minis now (you and nine), with four new ways of fighting:
  - Tackler: low and fast at the legs, a short leap into the knees that knocks them off their feet.
  - Pouncer: hangs back about 5 m, still and watching, then one long flying leap at the head.
  - Feinter: darts in and crouches to strike, backs off, once or twice, then the real one.
  - Opportunist: keeps its distance until they're down, stumbling or already being hit by another, then piles in.
  Still drawn instanced (10 draws for all of them).

BUILD 106
- Weapons, swinging: no more fixed swings. Hold the button and the mouse moves that arm wherever you like (round him,
  up, down, overhead and behind), drawn smoothly between physics steps. Heavy weapons drag: the arm is slow to get
  going and slow to stop with them, and keeps going a little after you stop.
- Weapons are 25% bigger. The sword is now the Broadsword (3 kg), the sledgehammer is 6 kg, the katana 1.3 kg.
- Heavy weapons weigh on you: with the broadsword or sledgehammer you can barely run (walking slows a little too).
  Being heavier or stronger (Density, Giant, Rubber Titan) makes them weigh that much less to you.
- A hand holding a weapon can't reach, grab, punch or be used by a power: the F punch uses the other hand (or none),
  Elastic won't stretch it, Bone Blades won't slash with it, Speed's flurry needs both hands free, Swarm's Split
  skips that arm, Flight's Skyfall needs the right hand.
- No weapons: more than 3x your size, smaller than normal, under 20 kg, or as a cloud or liquid. You drop what you
  hold the moment one of those happens (F1 says why).
- Elastic: a stretched arm wrapped round a wall or ceiling edge could be pulled straight through it. The joint that
  holds the hand to the arm can only pull in a straight line, and while letting go and reeling in it was pulled
  shorter than the hand was, so it dragged the hand straight at the wrist, through whatever the arm was wrapped round.
  Now that joint never pulls shorter than the hand is while the arm is wrapped round something, and the hand is
  drawn back along the arm, corner by corner. The corners are also kept until the hand can see the wrist again.

BUILD 105
- Weapons: knife, sword, katana, sledgehammer, grenade and a brick (the brick is a new model, the rest are the
  models you sent). Each is its real size, with its real colours (metal shines). They lie on the floor in front of
  you at the start; 8 lays them out again where you aim. Handle, guard, blade and head were worked out from each
  model's shape. See WEAPONS above for the controls.
- Cutting isn't like butter any more: a blade's swing has an energy (from how fast the weapon is really moving and
  how much weight is behind it), and every centimetre it goes through costs some: skin and fat 1.5 J, muscle 4 J,
  bone 60 J (marrow 5 J), brain 2 J. The cut stops where the energy runs out. Through skin and muscle it slows; at the
  bone it usually stops unless the swing was strong. Only a cut right across a limb takes it off. Leftover energy
  carries on into the next thing (through an arm and into the chest).
- New in HumanGore: BladeCut and Stab. New hooks in HumanMotion (a weapon drives the arm and turns the shoulders)
  and HumanCamera (holds still during a swing). The low poly shader has a weapon mode (colours, shiny metal).
- Not tuned in Unity yet: how fast the arm really moves in a swing decides everything, so check the F1 readout.

BUILD 104
- Speed, Reflexes: he crashed because nothing limited his speed to what he could stop for. His legs only push while
  a foot is down, which at 10x isn't often, so braking took far longer than the reflexes allowed for, and Reflex I
  and II only started braking when it was already too late. Now:
  - He never goes faster than he can stop for what's ahead, both the way he's heading and the way he's actually
    moving, and he always looks at least that far ahead.
  - His reflexes brake and turn him even mid-stride with both feet off the ground (they never push him faster).
  - A step aside is only taken if he can get across in time; otherwise he slows until he can.
  - Low cover is seen properly: the look-ahead runs from shin to waist height and only ignores the floor, not the
    top edge of cover.
  - Something is only called a wall if nothing gets round it just past it (before, something further on in the way
    of the side step made a pillar count as a wall).
  - Reflex III running along a wall steps out round pillars and cover next to it, and slows into corners before
    turning onto the next wall.
  Tested in a simple 2D model of the arena (random starts and directions, 100 runs per level, at 3x and 10x): no
  crashes at any level. Not tested in Unity.

BUILD 103
- Speed, afterimages: every level has them now, more and hotter the higher the level. Speed: 3 faint pale gold
  copies. Speed I: 5. Speed II: 8, gold to orange, smearing out behind you. Speed III: 12, white hot to deep red,
  stretched and streaked the way you ran. They're left every so far (not every so often), so they spread out more the
  faster you go, and they fade out after you stop. New shader, HumanGhost.shader: put it with the others. All the
  copies are drawn instanced (one draw per piece of your body).
- Speed, sliding: his legs were capped at a man's top stride rate (3.5 a second), so past about 10 m/s they slowed
  to that and he slid. Now they cycle up to 1.4x (Speed) to 2.8x (Speed III) as fast, held tighter so they keep up,
  and the planted foot skims along at whatever the stride still can't cover instead of being dragged.
- Speed, Wall Run I: it only looked 0.8 m ahead, which at Speed III is less than one physics step, so you hit the
  wall first. Now it looks as far ahead as you'll go in the next few steps, turns your speed upward and closes the last
  bit gently. Off the top, a little hop onto it.
- Speed, Reflexes reworked (the world slowing, sidestepping and catching bullets are gone). While you sprint they
  steer you: you keep a line (the way you're running), and something on it, you take the smallest step aside that
  gets round it. Reflex I: looks 0.35 s ahead, then carries on where it ends up; brakes for walls. Reflex II: 0.6 s
  ahead, and goes back to your line once past. Reflex III: 1 s ahead (at least 5 m), weaves through several things in
  a row, and a wall in the way (nothing gets round it) you run along it, round corners too, until you let go of
  sprint or turn away. With Reflexes, jump just before a wall to run up it instead.
- Speed, Lightspeed: X still crosses instantly, leaving afterimages all along the way. 0.75 s later a sonic boom
  goes off all along it at once: rings, dust, little craters, everyone near it thrown, hurt and knocked down, crates hit.
  The streak where you went glows and tightens until it goes off.

BUILD 102
- Mimic is removed. Delete PowerMimic.cs from Assets/Scripts, or Unity will give an error.

BUILD 101
- Swarm, the cloud: far less friction. Steering speeds it up (about half a second to full speed); let go and it keeps
  gliding, slowing gently (holding W for 2 s, it's still drifting 5 s later). Up and down glide the same way.
- Swarm, the cloud can't go higher than 30 m above the arena floor.

BUILD 100
- Swarm, Hive: the minis are him now, shrunk: every part is his own body shape (the three pieces of his torso, the
  muscle swell on his arms and legs, his head straight on his chest, no neck), posed joint by joint from his own
  skeleton, made of a few big flat panels (7 or 8 round), faceless. About 1,300 triangles a mini, 10 draws for all six.
  (HumanBody.Shape is public now so they can use his shapes.)
- Swarm, Split: the swarms are much easier to see: bigger chunks, more of them (30, 44 and 60 for a hand, forearm and
  upper arm), drawn about twice their size while away, and a lot more blood in the stream. Firing, the piece melts off
  him speck by speck as its chunks burst out. Coming home, the chunks wrap round the limb in a tightening spiral and go
  on in order from the joint to the tip, shrinking back to true size and sinking in while the limb builds back up
  speck by speck.
- Swarm, reforming: the pieces sweep in low and spiral up the tornado to their height, the tornado pulls in tight round
  him as he's built, and each part of him materialises speck by speck as its pieces sink in (feet first) instead of
  popping in. A gust off the floor as it spins up. About 1.4 s.

BUILD 99
- Coming back from a cloud (Swarm) or from goo (Ooze) no longer knocks him over. While a power had him hidden or
  liquid, the time off his feet kept counting, so the moment he was himself again it looked like a long fall.
- Swarm, the cloud: chunks of all sizes now: 3 big lumps (you can see a sixth of his head go by), 5 middling, lots of
  small bits. The chunks are only re-cut when he has changed (a wound, a lost limb), not every burst.
- Swarm, reforming: everything spins up into a little tornado where he'll stand, narrow at the floor and wide at the
  top, spinning faster and faster; then each piece whips out of it onto its own place on him, feet first, and each
  part of him appears as its pieces arrive. About a second.
- Swarm, Split (Z): 6 shots. Right hand, left hand (small swarms), right forearm, left forearm (medium), right upper
  arm, left upper arm (the biggest, hardest stinging). The piece vanishes from him and becomes a swarm of chunks of
  itself that streams like a ribbon to where you aim, whirls round whoever is there stinging them, then streams back
  and spirals in round the limb, building itself back on. A piece waits for the one it hangs from to be back first.
  No punching while any of your arm is away.
- Swarm, Hive: new minis, made like a smooth faceted ball (rings of flat panels): head, chest, hips, upper arms,
  forearms with hands, thighs, shins with feet, all jointed (knees and elbows bend). New AI: every punch is a crouch
  you can see coming, then a leap aimed at where the target will be. Circler (circles at changing speed, cuts in when
  it sees a chance), Charger (straight in, up to three punches in a row, then backs off), Zigzag (sharp zigs, leaps in
  off a zag from the side), Hopper (bounces non-stop, drops on heads from further off), Sneak (goes wide round to
  their back, hits the back of the head). They spread their attention over several people, keep a little room
  between them, hop over low things, and back off their own way after each punch.

BUILD 98
- Swarm: the cloud is real chunks of him now, not cubes. Each burst cuts 16 lumps out of his body as it is (wounds
  and all): skin where a lump reached his surface, fat, muscle, bone and organs on the cut faces, his blood soaked
  in. They fly out of where his parts were, float about with drops of his blood among them, and fly back into place
  when he reforms. Split swarms are made of the same chunks. 16 draws for the whole cloud, 1 for the blood.
- Swarm, Hive: six tiny faceless low poly copies of him (about 350 triangles each, one capsule each, no voxels or
  gore). You control one: WASD, Space jump, F jump-punch (it helps your aim at someone close in front). The other
  five each fight their own way: Circler (circles, strikes when it feels like it), Charger (straight in), Zigzag,
  Hopper (bounces non-stop, leaps in from further off), Sneak (goes round behind). Every punch is a man's punch.
  A bullet, a blast or a crate pops one into blood; if yours pops you carry on as the nearest one left. After 8 s
  they come back together into him where you are.

BUILD 97
- Elastic's stretched arm is back to its own bent drawing exactly as in build 54 (the tube stand-in is gone); the
  reapply-the-look safety net is gone too.
- F10 writes a check of how his look is being drawn to the Console and to diag.txt (path printed): which Human/LowPoly
  shader is loaded and how many copies, the render pipeline and its batching / GPU Resident Drawer settings, the body,
  puddle and slime materials, and what his chest and right arm are actually drawn with. For finding why a look (the
  stretched arm, Density's iron, slime puddles) isn't showing.

BUILD 96
- Elastic: the stretched arm is drawn as skin tubes along its line from shoulder to hand (the bend shader path was
  drawing nothing), his own upper arm and forearm hidden meanwhile.
- Elastic, Bounce: rubber punches damage walls and the floor again. A bouncy fist sprang back before the punch landed;
  while punching, the fist now has its own material that doesn't bounce, and the hit is checked a little wider.
- Elastic, Wrap II: holding on to a wall, pillar or cover, Z rips a chunk out of it (40 cubes, 120 as Rubber Titan) into
  that hand, to swing and throw like anything you yank. Only when the throw is ready; throwing it always starts the
  7.5 s rest, during which there's no ripping or yanking.
- Powers' looks on him (Density's iron, etc.) are put on again a few times a second even when unchanged, so if
  anything ever writes over them they come back.

BUILD 95
- Ooze: all slime has one look now (HumanDiag.cs      F10: a check of how his look is drawn (shader copies, pipeline, what his parts are drawn with) -> diag.txt
SlimeLook.cs, HumanGoo.shader): his body, the blob, drips, globs, the wave, and now
  the puddles, slime drops, splashes and melting bits too, which still went through the body shader's old puddle mode
  and came out skin coloured. Nothing outside the slime shader decides how slime looks any more, so it can't drift.
  HumanGoo.shader now supports GPU instancing (the puddles are drawn many at a time).
- Elastic: the stretched arm is drawn by hand every frame while it's bent (its own renderers off, its meshes drawn along
  the arm with bounds round the whole arm), so nothing else can hide it or have it culled.

BUILD 94
- Elastic: the stretched arm shows again wherever he is. Its soft rope lay on the floor taken as flat at height 0
  (true before the voxel floor), so in a crater (or anywhere off that height) the whole arm was pulled up into the
  ground out of sight and only the hand showed. It now rests on the real ground under each bit of it.

BUILD 93
- Giant: the bigger he is, the slower he goes (0.87x a normal man's speed at 1.5x, 0.78x at 2x, 0.68x at 3x, 0.57x at
  5x), in huge slow strides (the step rate follows, so his feet don't skate). Shrunk, he goes as fast as a man his size.

BUILD 92
- Giant: no longer slows down the bigger he gets. His own footsteps were digging craters with raised rims under him
  (and at 3x with Stomp II a proper crater every step), so he was wading in and out of holes. Footprints are now flat
  dents with no rim, never deeper than one cube however often they're trodden on, only from 3x up; the stomp
  shockwave no longer digs.

BUILD 91
- Giant, Micro Punch II: he no longer kills himself punching. The body he sends flying tore away right through him at
  17 m/s and the crash damage killed him. Now, for half a second after the hit, that body passes through him, and any
  other crash hurts him a third as much.

BUILD 90
- Giant, small: he walks and animates properly when shrunk. The walking still judged him by a normal man's speeds and
  distances (so a tiny man never counted as walking, his balance and foot clearance were full size, getting up lifted
  his hips to a full man's height), and his joints kept a full-size man's damping with a tiny man's muscles (held
  still). All of that now goes with his size, and contact is noticed sooner when he's small.
- Giant, Micro Punch II: no more growing for the punch. Shrunk, the punch hits with enormous knockback instead: people
  are sent flying (17 m/s), crates and loose things are thrown 7x as hard, with a burst of air and a camera kick.

BUILD 89
- Growing and shrinking (Giant, Rubber Titan) no longer deforms him. He now grows from the floor under him instead of
  from his hips (growing round his hips pushed his feet into the floor; the physics shoved them out and the joints were
  remade round wherever they'd got to, leaving gaps at his joints). And at every size step each part is put back
  exactly on its joint, hips outwards, before the joints are remade, so a stuck or pushed part can't leave a gap (any
  old gap closes at the next size change). Stretched Elastic arms are left as long as they are.

BUILD 88
- Carrying (lift, drag, throw, rip lumps out of walls, smash and throw the lump) moved into the shared power code
  (PowerCarry.cs), so any power can use it by saying how much it can lift. Density works as before.
- Giant carries too: 60 kg times his weight squared (about 300 kg at 1.5x, 1 t at 2x, 5 t at 3x, 37 t at 5x). Over
  140 kg he rips lumps out of walls, and the lumps can be as big as he is (up to 1500 cubes).
- Giant's punch knocks holes in walls and craters in the floor as big as he is (0.22 m x his size).
- Giant's whole body smashes the arena (1.4x and up): any part hitting a wall, pillar or cover knocks a hole as big as
  that part; falling over craters the floor, and his body coming down sends out a shockwave.
- Giant's stomping redone: every step at 1.5x and up thumps (dust ring off the floor, camera jolt, more the bigger he
  is), from 2x every footprint is a small crater. Stomp I: each step sends out a shockwave that knocks people and
  loose things over and away. Stomp II: crushes whoever is under the foot (with a burst of blood) and the footprint
  craters are deeper; from 3x each step digs a proper crater.

BUILD 87
- Giant: at any size he now moves exactly like a normal man, only scaled: the same timing, balance and punch. Before,
  his body got bigger and heavier but the forces moving it didn't, so a giant was floppy, slow, fell over and couldn't
  punch. Now (scaledPhysics in HumanMotion, only for Giant): gravity on him grows with his size, his muscles get size²
  more strength for longer, heavier limbs, his balance, lift and leg forces grow with him (the leg forces also count
  his extra weight now), stride and jump grow with him, and landings are judged at his scale. The punch's wind-up,
  strike and lunge grow with him too, and it reaches as far as his bigger fist. Shrunk works the same way down.

BUILD 86
- Giant: growing and shrinking work again. The smooth growth was worked out again from his size every frame, and at a
  normal frame rate one frame's step (about 2%) never reached the 4% he changes in, so he never changed. The smooth
  size now runs on its own and he follows it.

BUILD 85
- Ooze, Engulf III: dissolving a head (on someone, dead or alive, or a head lying loose) feeds him enough that his lost
  limbs grow back whole instead of half: everything he's lost (including parts that already grew back half) keeps
  growing until it's complete, for as long as he's been fed in the last 8 s. After about 3.5 s the head is dissolved
  away completely (whoever it belonged to dies). Engulf now goes for a head first when one is in reach, loose ones too.

BUILD 84
- Ooze, Engulf III: the flesh it dissolves turns to slime (green drops off the wound) and globs of it flow up the strand
  into him. Each one heals his most hurt part and his health (about 17 a second while dissolving someone), and for 2 s
  after, his goo grows lost parts back more than twice as fast.

BUILD 83
- Ooze abilities overhauled (PowerCarry.cs     carrying, ripping walls, the lump in his fist: shared by Density and Giant
SlimeLook.cs      the one slime material (HumanGoo.shader) everything made of Ooze's slime is drawn with
PowerOozeMoves.cs), each doing what its description says, all in slime:
  - Seep II (Z): he sinks into the floor as his blob flattens into a puddle, travels under it at 20 m/s as a line of
    bubbling slime (puddles and popping drops along the way), and wells up out of a puddle where you aim (15 m),
    rising as a growing blob. Nothing can touch him meanwhile.
  - Splash (V): he bursts into 4 globs (5 with Splash II) with a spray of drops. They fly out, bounce off walls, land
    with a splat and sit wobbling. V again (or after 2.5 s) they flow back across the floor into one (where he split,
    or with Splash II the one nearest your aim) and he rises out of it.
  - Engulf: touching someone while liquid wraps a wobbling shell of slime round their nearest limb (Engulf II: a ball
    round their head, smothering them) joined to his nearest hand by a stretching strand. He holds it out in front of
    him and drags them along wherever he slides, struggling. Engulf III dissolves what's inside. F flings them.
  - Primordial Soup (X): a real breaking wave of slime (rising to 2 m, curling over at the front, lumpy and tapering
    at the ends) surges where you aim at 12 m/s, spraying off its crest and leaving a wide slime trail, carrying
    everyone and everything in front of it along. After 2.5 s, or when it hits a wall, it crashes into a great splash
    that throws people, and he rises out of the puddle.

BUILD 82
- Ooze, liquid: he dies once 30% of his body (by weight) is gone (was 70%), and dies as goo: everything left of him
  turns to slime, slumps and melts into puddles on the floor, with a big puddle where he stood.

BUILD 81
- Ooze: slime blood only ever comes from his own wounds (people next to him bleed normally).
- Ooze, liquid: he heals with the Regeneration code (HumanRegen's goo mode, without Stronger, so no armour): wounds
  close, and lost parts grow back gradually from a lump at the joint, but only half: a lost limb grows back to half
  its length (nothing past it), a limb broken off part way grows back half of what's missing, and a lost head grows
  back as half a head.
- Ooze, liquid: nothing kills him (head blown off, decapitated, cut in half, bled out, brain destroyed) until 70% of
  his body (by weight) is gone; then he dissolves. Going solid with no head kills him. He oozes from wounds but
  never gushes.

BUILD 80
- Ooze: he bleeds green slime while liquid. Drops that start near him are slime drops; they leave no blood stains,
  just the odd little slime puddle where they land, and splashes on the floor near him are slime puddles.

BUILD 79
- Ooze: the slime look comes back every time you play (it was made once and remembered, but Unity throws it away
  when play stops; now it's made again whenever it's gone).
- Ooze: limbs cut or blown off while liquid stay slime and melt (the goo look was being put back to skin on anything
  that had come off).

BUILD 78
- Ooze, liquid: from the waist down he melts into one big blob of slime and slides around on it (WASD, Shift faster,
  Space hops), hunched right over and turning where he goes, leaving a slime trail. His legs are tucked away inside
  the blob. This replaces walking while liquid (which had stopped working).
- Ooze: anything cut or blown off him while liquid falls off as slime and melts into a green puddle (not a human
  limb). The goo grows back half of what was lost: the part that came off grows again from its joint, half its length,
  and nothing past it (lose an arm at the shoulder, get half an upper arm back).

BUILD 77
- Ooze: the hunch actually shows now (his balance was holding his chest upright; it now holds his hips tipped and his
  chest bent right over). The goo is only the tiniest bit see-through, and has wavy glossy folds crawling down him
  like slime sliding off, with long streaky highlights along them.

BUILD 76
- Ooze goo looks like glossy toy slime now: vivid green, deep green in the shade, bright yellow-green where lit,
  hot sharp highlights, bright sky streaks along the top, a light rim, only slightly see-through. Puddles match.

BUILD 75
- Ooze, liquid form: he turns into see-through green goo (new HumanGoo.shader: jelly-like, clearer in the middle and
  more solid round the edges, a wet highlight, light glowing through from behind, wobbling, and sagging underneath
  as if it's dripping off him). He hunches right over: back rounded, sunk at the knees, head craned forward, arms
  hanging heavy. Blobs of goo swell on him, sag and stretch down on a thinning neck, let go and drip to the floor,
  leaving little puddles.
  Put HumanGoo.shader in Assets/Resources with the other shaders (or in Always Included Shaders) so a built game
  keeps it; without it he's just tinted green like before.

BUILD 74
- Bone Blades, Ossuary: the extra arms last 10 s (X again pulls them in early), then rest 15 s.
- Bone Blades, Spines II: Z is now the porcupine. Bone spikes burst out all over him (chest, back, stomach, hips,
  head, arms and legs), then all fly off at once, straight out in every direction, along with his back spines.
  Rests 10 s.

BUILD 73
- Density: ripping walls works from 140 kg up (going heavy, x3 = about 230 kg, is enough; it was 500 kg).

BUILD 72
- Elastic: grabbing walls and the floor works again. A grab now also takes whatever is right at the fingertips when
  the physics hasn't reported a touch yet (a fast stretched hand could arrive between reports and never grab).
- Bone plates have rounded corners and edges (no more squares); a hit on a rounded-off corner counts as a gap.

BUILD 71
- Bone Blades plating redone like the Armored Titan: far fewer plates, big and flat (a few millimetres thick with a
  narrow chamfer), only where the big muscles are. I: two pecs, a six-pack, the shoulder blades, the lower back.
  II: a shoulder cap, a long forearm plate, the front of the thigh, a shin guard up over the knee. III: a brow plate,
  a jaw plate, the backs of the hands, the tops of the feet. His sides, the inside of his arms and legs, the joints,
  the neck and the eyes stay open: the weak spots. Blades unchanged.

BUILD 70
- Density carrying: he's tied to what he holds. He can't walk further from it than he can reach (it holds him back
  and draws him in), and if it's torn out of his hands he lets go, so no more throwing it from across the room.
  Dragging pulls twice as hard as lifting (along the ground, towards him), so heavy things really come along.
- Ripping walls: only when he weighs over 500 kg (the hint shows his weight). The lump (up to 4x4x4 cubes) goes into
  his fist and moves with his hand: F smashes with it (much harder than a punch, craters what it hits, the lump
  chips away), and letting go of the button throws it where you aim.

BUILD 69
- Bone Blades overhaul, all white/grey bone (BoneModels.cs):
  - Blades: a gnarled knuckle where it grows out of the forearm, a thick back with a crest down each flat, a groove,
    a chipped sharp edge hooking forward to a point. They grow out and pull in (not pop). Blades II: broader, longer,
    with a spur off the elbow. Blades III: a jagged bone-saw edge, longer still. A blade that breaks bursts in chips.
  - Plating: separate plates over his muscles like the Armored Titan, fitted to his own shape, with gaps at the
    seams, joints and face. I: chest, stomach, back, hips. II: arms and legs, thicker and greyer. III: hands, feet
    and a helmet, thickest. They grow on one after another. A hit on a plate does 50/40/30% and chips it; a hit in a
    gap hurts as normal. A plate that takes enough breaks off in chips and grows back (6 s, Marrow I 3 s, Marrow II
    1.5 s). A blade on a plate can't take the limb off. Bullets glance off plates (II sometimes, III often).
  - Spines: a row of back spines and horns on the shoulders; Spines II bigger with two more rows, and Z fires them
    off as real bone darts (they grow back).
  - Ossuary: two skeletal arms from his upper back (upper bone, two forearm bones, a blade, an elbow spike), held
    up like a mantis's, that lunge and stab at whoever is closest on their side, taking turns.
  - The hint shows how many plates are still on.

BUILD 68
- Density carrying: what he holds bumps into him again (it's never passed through him). Too heavy to lift really is
  dragged now: no lift at all, it sits on the floor under its full weight and he hauls it sideways by the spot he
  grabbed, so it scrapes and tips along.
- Debris damages the arena: anything that slams into the floor (a thrown or falling piece of wall, a crate) digs a
  crater as big as the hit, and walls, pillars and cover now break from lighter, faster hits too (a thrown crate).

BUILD 67
- Density can carry: hold a mouse button with a hand on something. He lifts 60 kg times his weight squared (15 kg
  light, 60 normal, 540 heavy, 1500 heavy with Iron I, 2000+ as a Neutron Star) and holds it out where you aim
  (press the other button too and both arms take it). Too heavy to lift, he drags it along the floor and it pulls
  back on him. At twice his weight or more, holding on to a wall, pillar or cover wall for a moment rips a lump out
  of it as big as he can lift, and anything left hanging falls. F throws what he's holding (harder the lighter it
  is for him). Things under 15 kg and people are still grabbed the normal way.
- Bone Blades: the blades, spines and Ossuary arms are white/grey bone now (a new bone look in the shader, no more
  flesh colour). The full overhaul (armour plates like the Armored Titan, levels you can see) is next.

BUILD 66
- Bone Blades: the blades, back spines and Ossuary's extra arms are modelled bone now (BoneShapes in PowerBones.cs):
  a knobbly growth where the blade comes out of the forearm, a thick spine with bony nodules, a sharp edge curving
  forward like a claw, a pointed tip, old ivory yellowing and stained near the root; serrated with Blades III.

BUILD 65
- Every power has the punch (F) and its impacts now, Regeneration and no power at all included (Elastic keeps its
  rubber punch).

BUILD 64
- Punches go left, right, left... (Elastic's rubber punches too).
- Elastic: a rubber punch only knocks 2 to 4 cubes out of a wall or the floor (no cracks or rim); Rubber Titan still
  blows full craters.

BUILD 63
- Punches (every power's F): a wind-up, the shoulders whipping round and a lunge in, the fist stopping dead on
  impact, dust and a ring of air off what it hits, and a camera kick as hard as the punch.
- Density: heavy punches get harder with each Iron level and knock craters in walls and the floor (1 cube at base,
  bigger with each Iron level). Neutron Star: punches and craters twice as big, twice the weight, half the damage.
- Elastic: a rubber punch into a wall or the floor knocks out 1 to 4 cubes; Rubber Titan's punch blows a proper
  crater and, on the floor, sends out a small shockwave.

BUILD 62
- Everything in the arena can be broken: the walls, pillars, cover walls and the roof are 20 cm voxels now. Hard
  hits (heavy bodies, thrown crates, falling pieces), explosions (key 2), shockwave craters next to them and bullets
  (a cube each) knock holes in them. Anything no longer held up (a pillar cut at the bottom, roof whose walls are
  gone, a slab knocked out) falls as one solid piece and breaks again when it lands; tiny bits crumble to rubble.
  Cheap: 32-cube blocks with merged faces and merged box colliders, rebuilt only when hit, at most 10 loose pieces.

BUILD 61
- Gliding: a head-first dive like the Fortnite skydive (arms swept back, legs straight together, toes pointed),
  with streaks of air off his hands and feet at speed.
- Craters: rubble in the bottom, an uneven rim, rays of debris streaking out, jagged cracks running across the floor
  from the rim, and dust darkening the floor round it.
- Neutron Star: no more beams; the spinning disc is now thick and 3D (layers turning at different speeds, and specks
  of light scattered through it along the spiral arms).

BUILD 60
- Iron: dark polished steel like a steel ball (mostly reflections: dark floor below, bright patches above, brushed
  streaks, a hot highlight), building up with each Iron upgrade.
- Craters shaped like real ones: a bowl about a fifth as deep as it is wide, a raised rim of thrown-up floor, a
  ragged outline and loose bits scattered round it. The floor can now rise as well as be dug.
- Gliding: skydiver-style flight (belly down, arms out, legs bent), steered by where you look; Feather II wobbles,
  Feather I is slow.
- Neutron Star: black core with a blazing ring, a glowing disc of matter falling in, sweeping pulsar beams, dust
  spiralling in, the floor caving in under him, and a blinding flash when it throws everything back out.

BUILD 59 (from your build 54)
- The arena floor is voxels now (15.6 cm cubes, up to 8 deep): big impacts dig craters. One mesh per 32 x 32 patch
  with flat areas merged, only dug patches rebuilt, and a single heightfield collider for the whole floor (no mesh
  colliders, nothing per voxel). Not under pillars, cover or next to the walls, so nothing is left floating.
- Density reworked: iron look by Iron level, keys rest 2 s, a much bigger and more dynamic shockwave, glide by Feather
  level (no more pale look), and a new Neutron Star (a black core, turning rings, dust spiralling in, and at the end
  everything is thrown back out: what it hits does the damage).
- Camera shake on big impacts.

BUILD 54
- Holding something (any power): the held thing no longer bumps against the hand and forearm holding it, so the hand
  never hurts it. Damage only comes from F, or from what a thrown thing hits.
- Yank: weight matters (feather-light small things, heavy things lag and sag); Rubber Titan lifts ten times as much.

BUILD 52
- Grabbing (every power): the hand sticks exactly where it grabbed. On the floor, walls or pillars it's pinned in
  place; on something that moves it stays on the same spot of it.
- Elastic: Wrap is now yank (swing anything you hold that can move with your aim, let go to throw; II twice as strong; 7.5 s rest).
  Slingshot cooldown 10 s, and its hands are pinned to the floor too.

BUILD 51
- Elastic: the arm is the soft rubber arm again everywhere (as in build 47); only the slingshot is dead straight.

BUILD 50
- Elastic: swinging pumps much more gently (Swing Pump 2.5, was 7). A hand left off the end of the arm (not
  stretching, not holding anything) is brought back before the wrist locks, so no more floating hands.

BUILD 49
- Elastic: the rope is back, but only once you let go (the slack arm drops, drapes and is dragged in); stretched or
  in the slingshot it's straight. Swinging: hanging from something high, WASD pumps the swing.

BUILD 48
- Elastic arms are dead straight from shoulder to hand while stretched.
- Jitter while hanging or reeling in: a stretched arm that's holding on goes slack (its muscles stop fighting a hand
  that can't move), the stretch takes his weight as a stiff spring instead of a hard stop, and reeling in (hold
  Space) pulls his whole body (or the thing, if it's lighter than him) smoothly instead of dragging him by the hand.

BUILD 47
- Elastic: hold Space to reel in (stops when you let go); grabbing fixes the arm's length; scroll up longer, scroll
  down shorter; with two holds the scroll works both arms (limited on two things that can't move); the slingshot
  bands are always tight and thin out the further back you go.
- Rubber Titan / Giant crumpling: a joint measures poses from how the parts sat when it was made, so the remade
  joints treated his bent pose as straight. Joints are now remade with each part lined up as when he was built.

BUILD 46
- Arena: walls 10 m high (pillars stay 4 m) and a roof (it casts no shadow, so the light is the same).
- Elastic: tight and straight while stretched (including the slingshot), only rope-like once you let go and it
  reels in. Space reels in fast in one go (Reach II); the scroll wheel only lets out now.
- Growing (Giant, Rubber Titan): every joint is now made again at the new size, so he really gets taller. Unity
  works a joint's attachment points out once, when it's made, which is why he only got fatter before.

BUILD 45
- Elastic: the arm keeps its own shape and stretches (longer, a little thinner the further it goes, never too thin),
  hanging like a rope; let go and it flops and drags back; no automatic pulling, the scroll wheel reels; much
  stronger slingshot, no grabbing while slingshotting or for 0.5 s after.
- Walking backwards: he keeps facing the way you look and walks backwards instead of turning round.

BUILD 44
- Elastic reworked (see ELASTIC above): the whole arm stretches, no stretching into thin air, arms flop and reel in,
  bend round corners, Wrap coils and squeezes, calm hanging from two holds, the new slingshot, Titan grows for real.
- Growing and shrinking (Giant, Rubber Titan) now makes him taller or shorter, not fatter: every part is moved to
  where it belongs at the new size and every joint is set up again at that size (HumanBody.SetSize).

BUILD 43 FIXES
- Shaking shoulders: the force that keeps his chest upright had a slowing-down part too strong for how easily the
  chest twists, so every physics step it overshot and flipped back (a buzz, 75 times a second, seen at the shoulders).
  It's now worked out round each of the part's own axes and capped at what that axis can take in one step.
- Regeneration colour: spots that healed from deeper than the skin (muscle growing back) showed the muscle colour
  instead of the Stronger colour. Healed spots now always show cement, dark cement, obsidian or Primal.

BUILD 42: THE OPTIMISATION RULES (Powers.txt) ON WHAT'S BUILT SO FAR
- Level of detail (rule 6): power effects (bubbles, flashes, blades, darts, afterimages, swarm pieces) aren't drawn
  when they're behind the camera or far away; small ones go sooner than big ones. PowerFx.DrawDistance (60 m).
- Reuse from a pool (rule 8): projectiles (darts now, every power's later) are reused instead of made each shot.
- Update less (rule 9): each power's hint line is worked out and drawn once a frame instead of twice, with no
  garbage from a new text style every frame.
- Already in from build 40: unchosen powers switched off, caps of 20 people and 20 objects, look only sent when it
  changes, the expensive collision only while Speed is going fast.
- Waiting for powers that aren't built yet: graphics card particles (VFX Graph, rule 10: fire, frost, water, wind),
  recorded ragdolls for crowds (rule 11: Hive, Legion), effect colliders on their own layers (rule 12: ice and earth
  walls, bubbles, portals). Giant's low-detail body when shrunk is still to do.

BUILD 41 FIXES
- Hands off the ends of the arms, and jittering shoulders: every joint now has its spot on the parent worked out
  once and pinned. Before, Unity re-worked it out from wherever the parts happened to be each time a joint setting
  changed (many times a second), so a joint pulled a little apart stayed apart and kept being re-centred.
- Arms have a bit more damping in their muscles so they settle instead of buzzing.

WHAT BUILD 40 DOES TO GO FASTER
- The freeze the first time a limb comes off: in the editor, Burst compiles each job the first time it's used, and
  the limb-cutting job was only ever used then. Now every wound job runs once (on a copy, changing nothing) when the
  game starts, so that wait happens at the start. Effect materials and meshes are made at the start too.
  If you still get a freeze: Jobs menu > Burst > make sure "Enable Compilation" is ticked. A built game compiles
  Burst ahead of time and never has this freeze.
- The F9 report now shows each script's worst single call (worstCallMs) next to its average, and a note naming the
  biggest spike. Losing a limb has its own timers ("Limb comes off"), so we can see exactly which part is slow.
- HumanSandbox.Update looked expensive because the damage from the test keys (1 to 4) was counted inside it. That
  now has its own timer ("Test keys 1 to 4"), so Update shows its real cost (tiny).
- Power scripts you haven't chosen switch themselves off: no Update, FixedUpdate or OnGUI from them each frame.
- A power's look (stone, ice, goo, plates) is only sent to the graphics card when it changes, not every frame.
- Every power that pushes or pulls a crowd affects 20 people and 20 objects at most.
- Speed: the expensive kind of collision checking (so he can't run through walls) is only on while he's going
  over 10 m/s; the rest of the time his parts use the cheap kind.
- Damage and bullets no longer make garbage each hit when checking for power armour.
- Not done yet: Giant's low-detail body when shrunk (rebuilding his voxel body at a different size is a bigger job).

WHAT BUILD 27 DOES TO GO FASTER
- Rebuilding a wounded part runs as Burst jobs across all your processor cores, and each part is cut into slices, so
  a small wound only rebuilds the slice it's in. Carving a big wound also runs as a job.
- Arms and legs use slightly bigger blocks (15 mm instead of 12 mm): about half the work. Limb Coarseness on
  HumanBody, set it to 1 for the old size.
- Blood on the floor is painted by the graphics card straight into its texture: no painting on the processor, no uploads.
- Flying blood drops are drawn in one go.
- No gore chunks: wounds don't throw out little cubes of him any more.
- Debris (crate beams, planks and splinters) has no physics at all: no colliders, no rigidbodies, not even
  objects. Each bit is just data that flies, spins, lands with one cheap ray and is gone about 2 seconds after it was
  made, all of one kind drawn in one go (HumanDebris.cs).
- Body parts that come off settle, then freeze (no more physics), like the bodies in Hitman. Shooting, blasting or
  grabbing one wakes it up again.
- A whole crate is one mesh until it breaks, the arena is one mesh.
- Physics runs 75 times a second instead of 100 (Physics Rate on HumanSandbox), and after a slow frame it no longer
  tries to catch up with lots of physics steps at once (the cause of the big stutters).

HIS INSIDES (like the 2D stickman)
Under the skin: a thin layer of yellow fat, then one smooth layer of muscle filling his whole shape (the head ball too),
with white tendons near the elbows, wrists, knees and ankles. Then a simple skeleton: one bone per arm and leg part with
proper joint ends and marrow inside, a spine of stacked vertebrae, a ribcage with a breastbone, collarbones, a pelvis,
a bone in each hand and foot, and a skull with dark eye sockets, a nose hole, teeth and a jaw, with a brain inside.
No face, no eyes, no hair. Wounds show whatever is really at that spot.

IF HIS KNEES OR ELBOWS BEND THE WRONG WAY
Select the Human object while playing and tick "Invert Joint X" on HumanBody (then press R). Tell me if you had to.

FILES
HumanBody.cs      builds the stickman: 16 solid parts, colliders, joints with the exact limits, painting and dents
HumanMotion.cs    active ragdoll: servo poses, balance only through the feet, walk, sprint, crouch, jump, fall, get up, grab
HumanHealth.cs    health, blood, bleeding, shock, heart rate, consciousness, organs, arteries, broken bones, severing, toughness
HumanVoxels.cs    his body parts are solid: whatever a wound opens shows the layer that's really there
HumanArena.cs     the arena
HumanCrate.cs     the crates you can push, grab, throw and break
HumanProfiler.cs  F9 performance report (JSON on your Desktop)
HumanAnatomy.cs   his insides (fat, muscle, skeleton, skull, brain) and the F3 layer view
HumanGore.cs      real damage: bullet tunnels, torn exits, blown-out craters and flying chunks, limbs breaking off where
                  they're shot or blown through, cut faces showing the inside, dents and bruises,
                  blood trickling down over him from every wound (and dripping off), blood painted on the ground,
                  bloody footprints, and friction burns (sliding along the ground bruises him, then grazes him raw)
                  HumanDamage (bottom of the file) is how anything hurts him: Shoot, Explode, Blast, Slash, Punch
HumanCamera.cs    third person camera
HumanLight.cs     feeds the shader its light (no shadows: every light's shadows are switched off when the game starts)
HumanPowers.cs    the power choice and the power tree (T)
HumanElastic.cs   the Elastic power (stretchy arms, slingshot, bounce)
HumanPowerTrees.cs every other power's tree (names, what each upgrade does, keys)
PowerKit.cs       what all the other powers share: keys, aiming, the F punch, shoves, effects
PowerDensity.cs   the Density power
PowerBones.cs     Bone Blades
PowerOoze.cs      Ooze
PowerGiant.cs     Giant
PowerSwarm.cs     Swarm
PowerWave.cs      the big ground shockwave (rings, dust, a travelling wave front, crater, camera shake)
VoxelFloor.cs     the arena floor as voxels that impacts dig craters into
BoneModels.cs     Bone Blades' bone, modelled in code: blades, horns, spines, long bones, armour plates fitted to him
PowerCarry.cs     carrying, ripping walls, the lump in his fist: shared by Density and Giant
PowerOozeMoves.cs Ooze's moves: seep, splash, engulf, the wave
HumanGoo.shader   Ooze's liquid body: see-through green goo, glossy, wobbling, sagging underneath
VoxelBlueprint.cs blueprints (from voxelize.py): reading them and building them in the world (test key 9)
VoxelTerrain.cs   the open world: the ground (voxels, made as you go), caves, lakes and rivers, trees, rocks, bushes, grass, flowers
VoxelHorizon.cs   the far horizon: low-detail land and water past the real ground
BiomeAtlas.cs     L: the biome map and list, click to go there
TreeGen.cs        the trees, made in code (every one different, 15 kinds) and their see-through leaves
GameSettings.cs   the graphics settings (F2), the time of day and the colour grading
VoxelWorld.cs     the walls, pillars, cover and roof as breakable voxels (holes, loose pieces that fall)
PowerSpeed.cs     Speed
HumanWeapon.cs    weapons: lying about, held, thrown (HumanWeapon), and the person using them (HumanWeapons)
WeaponModels.cs   the weapon models, baked in (made from the model files by a script, don't edit)
HumanGhost.shader Speed's afterimages (glowing, instanced). Put it with the other shaders.
PowerFlight.cs    Flight
HumanPowerFx.shader see-through glow for power effects (bubbles, flashes). Put it with the other shaders.
HumanRegen.cs     the Regeneration power (armour, speed, depth, regrowing limbs)
HumanDebris.cs    flying debris without physics, and loose body parts freezing once they settle
HumanJobs.cs      the Burst jobs that rebuild and carve his body parts
HumanLowPoly.shader  the matte look
HumanSplat.shader    paints the floor blood on the graphics card
HumanSky.shader      the sky: clouds, the sun, the stars and the moon
HumanWater.shader    the lakes and rivers
HumanSandbox.cs   test floor, slopes, sun, camera, spawning, test keys, readout

