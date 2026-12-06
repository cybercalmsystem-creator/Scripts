-- AsteroidGen.ms — cratered asteroid ("swiss cheese" rock): lumpy ellipsoid with ~550 round craters,
-- the biggest ones deep pits. Creates: Asteroid (Editable Poly), material Asteroid_Rock (Physical Material,
-- works in Arnold and Scanline), Arnold distant lights Asteroid_Sun / Asteroid_Fill, camera Asteroid_Cam.
-- Re-running replaces these objects. Change RNG_SEED for another asteroid, SEGS for density (vertices ~ 10*SEGS^2).
-- Run: fileIn @"<path>\AsteroidGen.ms"   (does not save the scene)
(
	local RNG_SEED = 11
	local SEGS = 110              -- 110 -> ~121k vertices
	local RADIUS = 100.0
	local STRETCH = [1.18, 1.0, 0.86]  -- ellipsoid stretch
	-- craters: count, min/max angular radius (rad), depth / radius, bowl power (higher = flatter floor, steeper wall), rim / depth
	local SPECS = #(#(16, 0.14, 0.26, 1.15, 3.2, 0.05), #(60, 0.06, 0.12, 0.85, 2.8, 0.07), \
	                #(190, 0.03, 0.055, 0.6, 2.4, 0.08), #(280, 0.017, 0.03, 0.5, 2.2, 0.06))

	fn latlon d = [acos (amax -1.0 (amin 1.0 d.z)), atan2 d.y d.x]
	fn rdir = ( local z = random -1.0 1.0; local a = random 0.0 360.0; local r = sqrt (1.0 - z*z); [r*cos a, r*sin a, z] )

	-- one crater: bowl depth kept as the deepest of overlapping craters (pits stay round), rims add up
	fn addCrater dirs cdep rim bins c rdeg D p rimH = (
		local Rdeg = rdeg * 1.6
		local ll = latlon c
		local la0 = amax 0 ((floor ((ll.x - Rdeg)/10.0)) as integer)
		local la1 = amin 17 ((floor ((ll.x + Rdeg)/10.0)) as integer)
		local sMin = amin (sin (amax 0.0 (ll.x - Rdeg))) (sin (amin 180.0 (ll.x + Rdeg)))
		local allLon = (sMin < 0.15) or (Rdeg / sMin >= 180.0)
		local j0 = 0; local j1 = 35
		if not allLon do ( local span = Rdeg / sMin; j0 = (floor ((ll.y - span + 180.0)/10.0)) as integer; j1 = (floor ((ll.y + span + 180.0)/10.0)) as integer )
		local cosLim = cos Rdeg
		for bi = la0 to la1 do for k = j0 to j1 do (
			local bj = (mod (k + 360) 36) as integer
			for idx in bins[bi*36 + bj + 1] do (
				local cd = dot dirs[idx] c
				if cd > cosLim do (
					local t = (acos (amin 1.0 cd)) / rdeg
					-- smoothstep on the bowl: no sharp crease at the crater edge (it showed as a saw-tooth rim)
					if t < 1.0 do ( local s = 1.0 - t^p; local v = -D * s * s * (3.0 - 2.0 * s); if v < cdep[idx] do cdep[idx] = v )
					local q = (t - 1.05) / 0.22
					rim[idx] += rimH * exp (-(q*q))
				)
			)
		)
	)

	local t0 = timeStamp()
	with undo off with redraw off (
		seed RNG_SEED
		delete (for o in objects where o.name == "Asteroid" or matchPattern o.name pattern:"Asteroid_*" collect o)

		-- geometry
		local g = Geosphere radius:RADIUS segs:SEGS baseType:2 smooth:true name:"Asteroid"
		convertToPoly g
		local n = polyop.getNumVerts g
		local pts = polyop.getVerts g #{1..n}
		local dirs = for p in pts collect normalize p
		local base = for i = 1 to n collect ((fractalNoise (dirs[i]*0.9) 0.5 2.0 2)*16.0 + (noise3 (dirs[i]*6.0 + [7,3,1]))*1.2)
		local cdep = for i = 1 to n collect 0.0
		local rim = for i = 1 to n collect 0.0
		local bins = for i = 1 to 18*36 collect #()     -- 10-degree lat/long bins: each crater only visits nearby vertices
		for i = 1 to n do (
			local ll = latlon dirs[i]
			local bi = amin 17 ((floor (ll.x/10.0)) as integer)
			local bj = amin 35 ((floor ((ll.y + 180.0)/10.0)) as integer)
			append bins[bi*36 + bj + 1] i
		)
		local cnt = 0
		for s in SPECS do for i = 1 to s[1] do (
			local r = random s[2] s[3]
			local D = r * RADIUS * s[4]
			addCrater dirs cdep rim bins (rdir()) (r * 180.0 / pi) D s[5] (D * s[6])
			cnt += 1
		)
		local newPts = for i = 1 to n collect (
			local rr = rim[i]; if cdep[i] < -1.0 do rr *= 0.3
			(dirs[i] * (RADIUS + base[i] + cdep[i] + rr)) * STRETCH )
		polyop.setVert g #{1..n} newPts
		g.rotation = eulerAngles 20 -15 30

		-- material: light grey-beige rock, darker patches, fine pitted bump
		local m = PhysicalMaterial name:"Asteroid_Rock"
		m.roughness = 0.85
		m.reflectivity = 0.25
		local tint = Noise name:"rock_tint" type:2 size:40 levels:4
		tint.color1 = color 120 116 108; tint.color2 = color 190 184 172
		m.base_color_map = tint
		local cell = Cellular name:"pits" size:4.0 spread:0.6 fractal:true iteration:3
		cell.cellColor = color 0 0 0; cell.divColor1 = color 255 255 255; cell.divColor2 = color 255 255 255
		local grain = Noise name:"grain" type:1 size:1.2 levels:3
		m.bump_map = Mix name:"bump_mix" map1:cell map2:grain mixAmount:35
		m.bump_map_amt = 1.0
		g.material = m

		-- lights (Arnold distant lights; Arnold ignores standard Max lights here)
		fn distant nm p expo col = (
			local l = Arnold_Light name:nm shapeType:1 intensity:1.0 exposure:expo color:col angle:0.5
			l.transform = matrixFromNormal (normalize p)   -- light shines along -Z: towards the origin
			l.pos = p
			l
		)
		distant "Asteroid_Sun" [-600, -80, 520] 2.5 (color 255 246 232)    -- raking light from the upper left: dark crater floors
		distant "Asteroid_Fill" [600, 400, -200] -2.0 (color 170 185 230)  -- faint cold fill on the shadow side

		-- camera
		local cam = Targetcamera name:"Asteroid_Cam" fov:40
		cam.pos = [-170, -470, 170]
		cam.target = Targetobject name:"Asteroid_Cam_Target" pos:[0,0,0]
		backgroundColor = black
		ambientColor = black
		viewport.setCamera cam

		format "[AsteroidGen] % vertices, % craters, % s\n" n cnt ((timeStamp() - t0)/1000.0)
	)
	redrawViews()
	OK
)
