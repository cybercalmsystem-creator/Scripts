-- Loads the hexagon sphere made by HexSphereModel.cs into the scene asteroid.max: the light mesh "hex_sphere" (356 triangles, baked
-- pictures) and the detailed surface "hex_sphere_highpoly", side by side on the layer "hex_sphere". exportHexSphere() writes the light mesh
-- as FBX for Unity (map 2 holds the number of the cell). The scene is NOT saved.
global hexDir = maxFilePath + "asteroids/hex_sphere/"
global hexV, hexN, hexT, hexC, hexF      -- filled by hex_sphere.ms

fn hexLayer = ( local l = LayerManager.getLayerFromName "hex_sphere"; if l == undefined do l = LayerManager.newLayerFromName "hex_sphere"; l.on = true; l )

fn hexLow spot =
(
	fileIn (hexDir + "hex_sphere.ms")
	-- one point for every corner of the sphere; the maps keep their own points
	local v = #(), id = #()
	for p in hexV do ( local k = 0; for i = 1 to v.count while k == 0 do (if distance v[i] p < 0.01 do k = i); if k == 0 do (append v p; k = v.count); append id k )
	local o = mesh vertices:v faces:(for f in hexF collect [id[f.x as integer], id[f.y as integer], id[f.z as integer]])
	o.name = "hex_sphere"
	meshop.setNumMaps o 3 keep:true
	for i = 1 to o.numfaces do setFaceSmoothGroup o i 1
	for c in #(#(1, hexT), #(2, hexC)) do
	(
		meshop.setMapSupport o c[1] true
		meshop.setNumMapVerts o c[1] c[2].count
		for i = 1 to c[2].count do meshop.setMapVert o c[1] i c[2][i]
		for i = 1 to hexF.count do meshop.setMapFace o c[1] i hexF[i]
	)
	update o
	fn pic s raw = (local f = hexDir + "hex_sphere_" + s + ".png"; Bitmaptexture name:("hex_sphere_" + s) bitmap:(if raw then openBitMap f colorSpace:"Raw" else openBitMap f))
	local m = PBRMetalRough name:"hex_sphere"      -- this material shows all its maps in the viewport
	m.base_color_map = pic "albedo" false; m.norm_map = pic "normal" true
	m.metalness = 1; m.roughness_map = pic "roughness" true      -- chrome
	-- a studio reflected in the ball and the glowing seams (space alone would leave chrome black)
	local c = OSLMap name:"hex_sphere_chrome"; c.OSLPath = hexDir + "HexChrome.osl"; c.OSLAutoUpdate = true; c.metal = hexDir + "hex_sphere_albedo.png"; c.glow = hexDir + "hex_sphere_emission.png"; c.strength = 0.6; m.emit_color_map = c
	o.material = m; showHWTextureMap m true
	o.pivot = [0, 0, 0]; o.pos = spot
	(hexLayer()).addNode o
	o
)

fn hexHigh spot =
(
	local before = objects.count
	importFile (hexDir + "hex_sphere_highpoly.obj") #noPrompt using:ObjImp
	if objects.count != before + 1 then throw ("import gave " + (objects.count - before) as string + " objects")
	local o = objects[objects.count]
	o.name = "hex_sphere_highpoly"; convertToPoly o
	-- rows of polygons of every cell: 3 seam, 6 frame, 5 groove, 11 panel
	local seam = #{}, frm = #{}, groove = #{}, panel = #{}, f = 0, i = 1
	while i <= hexC.count do
	(
		local n = 1; while i + n <= hexC.count and abs (hexC[i + n].x - hexC[i].x) < 0.001 do n += 1
		local m = n * 9
		seam += #{(f + 1)..(f + 3 * m)}; frm += #{(f + 3 * m + 1)..(f + 9 * m)}; groove += #{(f + 9 * m + 1)..(f + 14 * m)}; panel += #{(f + 14 * m + 1)..(f + 25 * m)}
		f += 25 * m; i += n
	)
	if f != polyop.getNumFaces o then throw ("polygons " + f as string + " / " + (polyop.getNumFaces o) as string)
	polyop.setFaceMatID o seam 1; polyop.setFaceMatID o frm 2; polyop.setFaceMatID o groove 3; polyop.setFaceMatID o panel 4
	fn part n c r t = (PhysicalMaterial name:n base_color:c roughness:r metalness:t)
	local mm = MultiMaterial numsubs:4 name:"hex_sphere_highpoly"
	mm[1] = part "hex_seam" (color 60 25 5) 0.6 0; mm[1].emission = 1; mm[1].emit_color = color 255 120 15; mm[1].emit_luminance = 1500
	mm[2] = part "hex_frame" (color 148 149 151) 0.55 0.55; mm[3] = part "hex_groove" (color 50 50 52) 0.6 0.4; mm[4] = part "hex_panel" (color 188 189 191) 0.25 0.55
	o.material = mm
	o.pivot = [0, 0, 0]; o.pos = spot
	(hexLayer()).addNode o
	o
)

fn importHexSphere spot:[27800, 0, 0] =
(
	if (getNodeByName "hex_sphere") != undefined then return "hex_sphere is already here"
	local a = hexLow spot, b = hexHigh (spot + [3800, 0, 0])
	a.name + " " + (getPolygonCount a)[1] as string + " triangles, " + (getNumVerts a.mesh) as string + " points; " + b.name + " " + (getPolygonCount b)[1] as string + " polygons; size " + (a.max - a.min) as string + " / " + (b.max - b.min) as string
)

fn exportHexSphere file =
(
	local o = getNodeByName "hex_sphere", was = selection as array, spot = o.pos
	pluginManager.loadClass FBXEXP
	FBXExporterSetParam "ResetExport"
	FBXExporterSetParam "SmoothingGroups" true; FBXExporterSetParam "Animation" false; FBXExporterSetParam "Cameras" false; FBXExporterSetParam "Lights" false
	FBXExporterSetParam "EmbedTextures" false; FBXExporterSetParam "UpAxis" "Y"
	o.pos = [0, 0, 0]; select o
	local ok = exportFile file #noPrompt selectedOnly:true using:FBXEXP
	o.pos = spot; if was.count > 0 then select was else clearSelection()
	ok
)
