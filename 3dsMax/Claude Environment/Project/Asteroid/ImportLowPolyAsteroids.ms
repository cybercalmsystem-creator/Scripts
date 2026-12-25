-- Puts the low-poly asteroids made by LowPolyAsteroids.cs in place of the detailed ones (scene asteroid.max).
-- importLowPoly <number 0..30> (0 = asteroid_main): the detailed asteroid is renamed to <name>_highpoly and hidden on the layer
-- "asteroids_highpoly"; the light one takes its name and place; its two far levels lie hidden on the layer "asteroids_LOD".
-- restoreHighPoly() brings the detailed ones back. The scene is NOT saved.
global asteroidLowDir = maxFilePath + "asteroids/lowpoly/"

fn lowLayer n hide =
(
	local l = LayerManager.getLayerFromName n
	if l == undefined do l = LayerManager.newLayerFromName n
	l.on = not hide
	l
)

fn lowMaterial n =
(
	fn map file raw = (local bm = if raw then openBitMap file colorSpace:"Raw" else openBitMap file; Bitmaptexture name:(getFilenameFile file) bitmap:bm)
	local m = PhysicalMaterial name:(n + "_low")
	m.base_color_map = map (asteroidLowDir + n + "_albedo.png") false
	m.roughness = 0.95; m.reflectivity = 0.15; m.metalness = 0
	local b = Normal_Bump name:(n + "_low_normal")
	b.normal_map = map (asteroidLowDir + n + "_normal.png") true
	b.flipgreen = true      -- the picture is OpenGL (Y+), as Unity wants it; Max wants Y-
	m.bump_map = b; m.bump_map_amt = 1.0
	m
)

fn lowObject file n =
(
	local before = objects.count
	importFile (asteroidLowDir + file + ".obj") #noPrompt using:ObjImp
	if objects.count != before + 1 then throw (file + ": import gave " + (objects.count - before) as string + " objects")
	local o = objects[objects.count]
	o.name = n
	o.pivot = [0, 0, 0]
	o
)

fn importLowPoly i =
(
	local n = if i == 0 then "asteroid_main" else ("asteroid_" + formattedPrint i format:"02d")
	if (getNodeByName (n + "_highpoly")) != undefined then return (n + " is already light")
	local hi = getNodeByName n
	if hi == undefined then return (n + " is not in the scene")
	local spot = hi.pos + hi.objectoffsetpos      -- where the middle of the detailed asteroid stands
	hi.name = n + "_highpoly"
	(lowLayer "asteroids_highpoly" true).addNode hi
	local m = lowMaterial n
	local o = lowObject n n
	o.material = m
	showTextureMap m true
	(lowLayer "asteroids" false).addNode o
	o.pos = spot
	for k = 1 to 2 do
	(
		local l = lowObject (n + "_LOD" + k as string) (n + "_LOD" + k as string)
		l.material = m
		(lowLayer "asteroids_LOD" true).addNode l
		l.pos = spot
	)
	n + ": " + (getPolygonCount o)[1] as string + " triangles instead of " + (getPolygonCount hi)[1] as string + " polygons; middle off by " + (distance o.center hi.center) as string + ", size " + (o.max - o.min) as string + " / " + (hi.max - hi.min) as string
)

fn restoreHighPoly =
(
	for h in (for x in geometry where matchPattern x.name pattern:"asteroid_*_highpoly" collect x) do
	(
		local n = substring h.name 1 (h.name.count - 9)
		for s in #("", "_LOD1", "_LOD2") do (local o = getNodeByName (n + s); if o != undefined do delete o)
		h.name = n
		(lowLayer "asteroids" false).addNode h
	)
)
