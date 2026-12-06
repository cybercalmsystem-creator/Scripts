-- SingleIslandUnwrap.ms — one continuous UV island (channel 1) for a closed, rock-like Editable Poly.
-- A closed surface cannot be flattened without a cut, so the script cuts ONE seam: the shortest edge path
-- from the top vertex to the bottom vertex (the surface becomes a disk), builds the UV topology itself
-- (only seam vertices are split), then Unfold3D Solve flattens it and Unfold3D Pack fits it into 0..1.
-- Used for rock001 in asteroid.max (06.12.2026): 2048 tris -> 1 island, 0 overlaps, 0 flipped, coverage 65%.
--
-- Full pipeline for a rock (uses Tools/lowpoly_bake.ms from 3D-Assistant):
--   fileIn @"<repo>\3dsMax\Claude Environment\Project\3D-Assistant\Tools\lowpoly_bake.ms"
--   fileIn @"<repo>\3dsMax\Claude Environment\Project\Asteroid\SingleIslandUnwrap.ms"
--   lp = LB_makeLowPoly $rock001 "rock001_LP" 2070     -- ProOptimizer; 2070 gave exactly 2048 tris
--   LB_clean lp smoothAngle:180.0
--   SIU_unwrap lp
--   LB_bake lp $rock001 @"<texture folder>" "rock001" cagePush:4.0   -- T_rock001_Normal.png, MikkT, Y+ (OpenGL)
-- Does not save the scene.

fn SIU_unwrap lp =
(
	local um = lp.modifiers[#Unwrap_UVW]; if um != undefined do deleteModifier lp um
	collapseStack lp
	local nv = polyop.getNumVerts lp
	local nf = polyop.getNumFaces lp
	-- poles
	local vTop = 1; local vBot = 1
	for v = 1 to nv do ( local p = polyop.getVert lp v; if p.z > (polyop.getVert lp vTop).z do vTop = v; if p.z < (polyop.getVert lp vBot).z do vBot = v )
	-- shortest edge path (Dijkstra)
	local dist = for v = 1 to nv collect 1e30
	local prevE = for v = 1 to nv collect 0
	local doneV = #{}
	dist[vTop] = 0.0
	for it = 1 to nv do (
		local best = 0; local bd = 1e30
		for v = 1 to nv where not doneV[v] and dist[v] < bd do ( bd = dist[v]; best = v )
		if best == 0 or best == vBot do exit
		doneV[best] = true
		for e in (polyop.getEdgesUsingVert lp best) do (
			local ev = polyop.getEdgeVerts lp e
			local o = if ev[1] == best then ev[2] else ev[1]
			local nd = bd + distance (polyop.getVert lp best) (polyop.getVert lp o)
			if nd < dist[o] do ( dist[o] = nd; prevE[o] = e )
		)
	)
	local seam = #{}; local path = #(vBot); local v = vBot
	while v != vTop do ( local e = prevE[v]; seam[e] = true; local ev = polyop.getEdgeVerts lp e; v = if ev[1] == v then ev[2] else ev[1]; append path v )
	-- UV topology: one map vertex per geometry vertex, a second one for every inner seam vertex
	local cornerMap = for f = 1 to nf collect (polyop.getFaceVerts lp f)
	local srcOf = #()
	for i = 2 to path.count - 1 do (
		local sv = path[i]
		local fs = (polyop.getFacesUsingVert lp sv) as array
		local grp = for f in fs collect 0
		local g = 0
		for k = 1 to fs.count where grp[k] == 0 do (        -- faces around sv, split into two fans by the seam
			g += 1; grp[k] = g
			local stack = #(k)
			while stack.count > 0 do (
				local a = stack[stack.count]; deleteItem stack stack.count
				local ea = (polyop.getFaceEdges lp fs[a]) as bitarray
				for b = 1 to fs.count where grp[b] == 0 do (
					local linked = false
					for e in (ea * ((polyop.getFaceEdges lp fs[b]) as bitarray)) where not seam[e] and (findItem (polyop.getEdgeVerts lp e) sv) > 0 do linked = true
					if linked do ( grp[b] = g; append stack b )
				)
			)
		)
		if g >= 2 do (
			append srcOf sv
			for k = 1 to fs.count where grp[k] == 2 do ( local idx = findItem (polyop.getFaceVerts lp fs[k]) sv; cornerMap[fs[k]][idx] = nv + srcOf.count )
		)
	)
	polyop.setMapSupport lp 1 true
	polyop.setNumMapVerts lp 1 (nv + srcOf.count) keep:false
	local c = (lp.min + lp.max) / 2.0
	for v = 1 to nv + srcOf.count do (                         -- start layout: spherical (the solver replaces it)
		local gv = if v <= nv then v else srcOf[v - nv]
		local d = normalize ((polyop.getVert lp gv) - c)
		polyop.setMapVert lp 1 v [0.5 + (atan2 d.y d.x)/360.0, 0.5 + d.z*0.5, 0]
	)
	polyop.setNumMapFaces lp 1 nf keep:false
	for f = 1 to nf do polyop.setMapFace lp 1 f cornerMap[f]
	-- flatten and pack
	local u = Unwrap_UVW()
	addModifier lp u
	select lp
	max modify mode
	modPanel.setCurrentObject u
	u.setMapChannel 1
	u.selectFaces #{1..nf}; u.Unfold3DSolve()
	u.selectFaces #{1..nf}; u.Unfold3DPack()
	u.selectFaces #{}; u.selectOverlappedFaces()
	local ov = (u.getSelectedFaces()).numberSet
	u.selectFaces #{1}; u.selectElement()
	local isl = (u.getSelectedFaces()).numberSet
	u.selectFaces #{}
	collapseStack lp
	format "[SingleIslandUnwrap] seam % edges, island %/% faces, overlapped %\n" seam.numberSet isl nf ov
	#(isl == nf, ov)
)
