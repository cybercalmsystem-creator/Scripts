-- TwoIslandUnwrap.ms — tidy UV for a closed rock-like Editable Poly: two islands (two halves of the rock).
--   1. Split plane: through the centre, perpendicular to the shortest bounding-box axis.
--   2. Faces go to the half their centre lies in; stray pieces join the other half; the boundary is then
--      straightened (a face whose neighbours are mostly on the other side moves there) -> a smooth seam ring.
--   3. UV topology built directly (one map vertex per vertex and half), Unfold3D Solve flattens both halves.
--   4. Packing: both islands at one scale (equal texel density), rotated in 15-degree steps and placed on the
--      diagonal of the 0..1 square (separated by a line x+y=c, so they never overlap), padding 0.012.
-- rock_LP in asteroid.max (06.12.2026): 1019 quads, area stretch p10..p90 0.77..1.27, coverage 51%.
-- Usage: fileIn this file;  TIU_unwrap $rock_LP     (Reset XForm the object first; does not save the scene)
-- No undo / no Unwrap modifier deletion: on 3ds Max 2027 that crashed Max (06.12.2026).

fn TIU_faceNbrs lp f = ( local r = #(); for e in (polyop.getFaceEdges lp f) do for g in (polyop.getFacesUsingEdge lp e) where g != f do append r g; r )
fn TIU_rot2 p c ang = ( local d = p - c; [d.x*cos ang - d.y*sin ang, d.x*sin ang + d.y*cos ang, 0] )
fn TIU_findR par i = ( while par[i] != i do ( par[i] = par[par[i]]; i = par[i] ); i )

fn TIU_keepLargest reg nbr nf =
(
	for r = 1 to 2 do (
		local comp = for f = 1 to nf collect 0; local ncomp = 0; local sizes = #()
		for f = 1 to nf where reg[f] == r and comp[f] == 0 do (
			ncomp += 1; local cnt = 0; local st = #(f); comp[f] = ncomp
			while st.count > 0 do ( local a = st[st.count]; deleteItem st st.count; cnt += 1; for b in nbr[a] where reg[b] == r and comp[b] == 0 do ( comp[b] = ncomp; append st b ) )
			append sizes cnt )
		if ncomp > 1 do ( local big = 1; for i = 2 to ncomp where sizes[i] > sizes[big] do big = i; for f = 1 to nf where reg[f] == r and comp[f] != big do reg[f] = 3 - r )
	)
	reg
)

fn TIU_unwrap lp pad:0.012 gap:0.02 =
(
	convertToPoly lp
	local nf = polyop.getNumFaces lp
	local nv = polyop.getNumVerts lp
	-- 1-2: halves
	local cen = for f = 1 to nf collect (polyop.getFaceCenter lp f)
	local sz = lp.max - lp.min
	local ax = if sz.z <= sz.x and sz.z <= sz.y then 3 else if sz.x <= sz.y then 1 else 2
	local c0 = 0.0; for c in cen do c0 += c[ax]; c0 /= nf
	local reg = for f = 1 to nf collect (if cen[f][ax] > c0 then 1 else 2)
	local nbr = for f = 1 to nf collect (TIU_faceNbrs lp f)
	reg = TIU_keepLargest reg nbr nf
	for it = 1 to 6 do (                              -- straighten the seam
		local changed = 0
		for f = 1 to nf do (
			local other = 0; for g in nbr[f] where reg[g] != reg[f] do other += 1
			if other * 2 > nbr[f].count do ( reg[f] = 3 - reg[f]; changed += 1 )
		)
		reg = TIU_keepLargest reg nbr nf
		if changed == 0 do exit
	)
	local seamLen = 0
	for e = 1 to polyop.getNumEdges lp do ( local fs = (polyop.getFacesUsingEdge lp e) as array; if fs.count == 2 and reg[fs[1]] != reg[fs[2]] do seamLen += 1 )
	-- 3: UV topology + flatten
	local mid = for v = 1 to nv collect #(0, 0)
	local srcV = #(); local mapFaces = #()
	for f = 1 to nf do (
		local gv = polyop.getFaceVerts lp f
		append mapFaces (for v in gv collect ( if mid[v][reg[f]] == 0 do ( append srcV v; mid[v][reg[f]] = srcV.count ); mid[v][reg[f]] ))
	)
	polyop.setMapSupport lp 1 true
	polyop.setNumMapVerts lp 1 srcV.count keep:false
	local a1 = if ax == 1 then 2 else 1; local a2 = if ax == 3 then 2 else 3
	local mn = lp.min
	for i = 1 to srcV.count do ( local p = polyop.getVert lp srcV[i]; polyop.setMapVert lp 1 i [(p[a1]-mn[a1])/sz[a1], (p[a2]-mn[a2])/sz[a2], 0] )
	polyop.setNumMapFaces lp 1 nf keep:false
	for f = 1 to nf do polyop.setMapFace lp 1 f mapFaces[f]
	local u = Unwrap_UVW()
	addModifier lp u
	select lp
	max modify mode
	modPanel.setCurrentObject u
	u.setMapChannel 1
	u.selectFaces #{1..nf}
	u.Unfold3DSolve()
	u.selectFaces #{}
	collapseStack lp
	-- 4: diagonal packing
	local nmv = polyop.getNumMapVerts lp 1
	local par = for i = 1 to nmv collect i
	for f = 1 to nf do ( local mf = polyop.getMapFace lp 1 f; local r0 = TIU_findR par mf[1]; for k = 2 to mf.count do ( local r = TIU_findR par mf[k]; if r != r0 do par[r] = r0 ) )
	local roots = #(); local isl = for i = 1 to nmv collect 0
	for i = 1 to nmv do ( local r = TIU_findR par i; local j = findItem roots r; if j == 0 do ( append roots r; j = roots.count ); isl[i] = j )
	if roots.count != 2 do ( format "[TwoIslandUnwrap] expected 2 islands, got %\n" roots.count; return false )
	local pts = for i = 1 to nmv collect (polyop.getMapVert lp 1 i)
	local ctr = #([0,0,0],[0,0,0]); local cn = #(0,0)
	for i = 1 to nmv do ( ctr[isl[i]] += pts[i]; cn[isl[i]] += 1 )
	for k = 1 to 2 do ctr[k] /= cn[k]
	local L = 1.0 - 2.0*pad
	local best = #(0.0, 0, 0)
	for angA = 0 to 345 by 15 do for angB = 0 to 345 by 15 do (
		local A = for i = 1 to nmv where isl[i] == 1 collect TIU_rot2 pts[i] ctr[1] angA
		local B = for i = 1 to nmv where isl[i] == 2 collect TIU_rot2 pts[i] ctr[2] angB
		local loA = [1e9,1e9]; local hiA = [-1e9,-1e9]; local sumA = -1e9
		for p in A do ( loA.x = amin loA.x p.x; loA.y = amin loA.y p.y; hiA.x = amax hiA.x p.x; hiA.y = amax hiA.y p.y )
		for p in A do sumA = amax sumA ((p.x - loA.x) + (p.y - loA.y))
		local loB = [1e9,1e9]; local hiB = [-1e9,-1e9]; local sumB = -1e9
		for p in B do ( loB.x = amin loB.x p.x; loB.y = amin loB.y p.y; hiB.x = amax hiB.x p.x; hiB.y = amax hiB.y p.y )
		for p in B do sumB = amax sumB ((hiB.x - p.x) + (hiB.y - p.y))
		local s = amin (L / (amax (hiA.x-loA.x) (hiA.y-loA.y))) (L / (amax (hiB.x-loB.x) (hiB.y-loB.y)))
		s = amin s ((2.0*L - gap) / (sumA + sumB))
		if s > best[1] do best = #(s, angA, angB)
	)
	local s = best[1]
	local newP = deepCopy pts
	for k = 1 to 2 do (
		local idx = for i = 1 to nmv where isl[i] == k collect i
		local R = for i in idx collect ((TIU_rot2 pts[i] ctr[k] best[k+1]) * s)
		local lo = [1e9,1e9,0]; local hi = [-1e9,-1e9,0]
		for p in R do ( lo.x = amin lo.x p.x; lo.y = amin lo.y p.y; hi.x = amax hi.x p.x; hi.y = amax hi.y p.y )
		local shift = if k == 1 then ([pad,pad,0] - lo) else ([1.0-pad,1.0-pad,0] - hi)
		for j = 1 to idx.count do newP[idx[j]] = R[j] + shift
	)
	for i = 1 to nmv do polyop.setMapVert lp 1 i newP[i]
	-- report: coverage, flipped, area stretch
	local m = snapshotAsMesh lp
	local area = 0.0; local A3 = 0.0; local neg = 0; local rat = #()
	for f = 1 to m.numfaces do (
		local tf = meshop.getMapFace m 1 f
		local p1 = meshop.getMapVert m 1 tf.x; local p2 = meshop.getMapVert m 1 tf.y; local p3 = meshop.getMapVert m 1 tf.z
		local sa = ((p2.x-p1.x)*(p3.y-p1.y) - (p3.x-p1.x)*(p2.y-p1.y)) / 2.0
		if sa <= 0 do neg += 1
		area += abs sa; local g = meshop.getFaceArea m f; A3 += g; append rat #(abs sa, g) )
	delete m
	local kk = area / A3
	local dv = for r in rat collect (r[1] / (r[2]*kk)); sort dv
	format "[TwoIslandUnwrap] seam % edges, halves split on axis %, coverage %\%, flipped %, stretch p10 % p90 %\n" seamLen ax (formattedPrint (area*100) format:".1f") neg (formattedPrint dv[(dv.count*0.1) as integer + 1] format:".2f") (formattedPrint dv[(dv.count*0.9) as integer] format:".2f")
	#(seamLen, area*100, neg)
)
