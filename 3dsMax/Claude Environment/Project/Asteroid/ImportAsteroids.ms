-- Loads the asteroids made by CrateredAsteroids.cs: mesh, Physical material with colour and normal maps, layer "asteroids".
-- importAsteroid <number 0..30> (0 = asteroid_main); an asteroid that is already in the scene is left alone.
-- The wall of variations stands in the XZ plane: look at it in the Front view.
global asteroidDir = maxFilePath + "asteroids/"
global asteroidOrigin = [16000, 0, 0]

fn asteroidMap file isColour =
(
	local bm = if isColour then openBitMap file else openBitMap file colorSpace:"Raw"   -- a normal map holds directions, not colour
	local t = Bitmaptexture name:(getFilenameFile file) bitmap:bm
	t
)

fn asteroidMaterial n =
(
	local m = PhysicalMaterial name:n
	m.base_color_map = asteroidMap (asteroidDir + n + "_albedo.png") true
	m.roughness = 0.95; m.reflectivity = 0.15; m.metalness = 0
	local b = Normal_Bump name:(n + "_normal")
	b.normal_map = asteroidMap (asteroidDir + n + "_normal.png") false
	b.flipgreen = true      -- the picture is OpenGL (Y+), as Unity wants it; Max wants Y-
	m.bump_map = b; m.bump_map_amt = 1.0
	m
)

fn importAsteroid i =
(
	local n = if i == 0 then "asteroid_main" else ("asteroid_" + formattedPrint i format:"02d")
	if (getNodeByName n) != undefined then return (n + " is already here")
	local before = objects.count
	importFile (asteroidDir + n + ".obj") #noPrompt using:ObjImp
	if objects.count != before + 1 then return (n + ": import gave " + (objects.count - before) as string + " objects")
	local o = objects[objects.count]
	o.name = n
	if classOf o != Editable_Poly do convertToPoly o
	o.material = asteroidMaterial n
	showTextureMap o.material true
	local lay = LayerManager.getLayerFromName "asteroids"
	if lay == undefined do lay = LayerManager.newLayerFromName "asteroids"
	lay.addNode o
	centerPivot o
	o.pos = if i == 0 then asteroidOrigin - [2600, 0, 0] else asteroidOrigin + [mod (i - 1) 6 * 1900, 0, (2 - (i - 1) / 6) * 1500]
	n + " " + (polyop.getNumFaces o) as string + " " + (o.max - o.min) as string
)
