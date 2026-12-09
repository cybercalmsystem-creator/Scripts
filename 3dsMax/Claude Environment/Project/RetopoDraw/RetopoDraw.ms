/*  RetopoDraw.ms  —  ручная ретопология линиями по поверхности (3ds Max 2022+)

    Как пользоваться:
      1. Run Script -> откроется окно RetopoDraw.
      2. "Pick surface" — выбрать хай-поли модель (по ней рисуем).
      3. "Draw lines" — рисовать ЛКМ с зажатием по модели. Каждый мазок = одна линия.
         ПКМ или повторный клик по кнопке — выйти из рисования.
         Линии хранятся в сплайне "<модель>_RetopoLines" — его можно править вручную.
      4. Рисовать сетку: одна группа линий вдоль формы, вторая поперёк.
         Пересечения линий станут вершинами, ячейки сетки — полигонами.
         Конец линии, который почти касается другой линии (ближе Snap distance),
         приклеивается к ней (Т-соединение).
      5. Полигоны строятся автоматически после каждой линии (галочка
         "Строить автоматически"), а также после удаления линий и смены
         Snap distance / Max sides. Ctrl+Z убирает линию вместе с перестройкой.
         "Build polygons" — построить вручную (нужно после ручной правки сплайна).
         Результат — Editable Poly "<модель>_Retopo", вершины прижаты к поверхности.
         Ячейки с числом сторон больше Max sides и незамкнутые хвосты линий пропускаются.

    Совет: Snap distance должен быть больше шага линии и меньше размера ячейки.
*/

global RetopoDraw_Rollout
global RetopoDraw_Tool

global rd_target      = undefined
global rd_linesNode   = undefined
global rd_resultNode  = undefined
global rd_rm          = undefined
global rd_mesh        = undefined
global rd_curPts      = #()
global rd_curNrm      = #()
global rd_drawing     = false
global rd_stepLen     = 2.0
global rd_offsetLen   = 0.2
global rd_weldTol     = 4.0
global rd_maxSides    = 4
global rd_smoothIt    = 2
global rd_projectRes  = true
global rd_lastStats   = ""
global rd_autoBuild   = true
global rd_build

-- ---------------------------------------------------------------- surface
fn rd_initTarget obj = (
	rd_target = obj
	rd_mesh = snapshotAsMesh obj
	rd_rm = RayMeshGridIntersect()
	rd_rm.Initialize 40
	rd_rm.addNode obj
	rd_rm.buildGrid()
	true
)

fn rd_targetOk = (rd_target != undefined and isValidNode rd_target and rd_rm != undefined)

fn rd_faceHit f bary = (
	fc = getFace rd_mesh f
	p = (getVert rd_mesh fc.x)*bary.x + (getVert rd_mesh fc.y)*bary.y + (getVert rd_mesh fc.z)*bary.z
	#(p, getFaceNormal rd_mesh f)
)

-- ray -> nearest surface hit #(point, normal) or undefined
fn rd_rayHit pos dir = (
	cnt = rd_rm.intersectRay pos dir true
	if cnt == undefined or cnt == 0 then undefined else (
		idx = rd_rm.getClosestHit()
		rd_faceHit (rd_rm.getHitFace idx) (rd_rm.getHitBary idx)
	)
)

-- closest point on triangle (Ericson, Real-Time Collision Detection 5.1.5)
fn rd_closestOnTri p a b c = (
	ab = b - a; ac = c - a; ap = p - a
	d1 = dot ab ap; d2 = dot ac ap
	if d1 <= 0 and d2 <= 0 then return a
	bp = p - b; d3 = dot ab bp; d4 = dot ac bp
	if d3 >= 0 and d4 <= d3 then return b
	vc = d1*d4 - d3*d2
	if vc <= 0 and d1 >= 0 and d3 <= 0 then return (a + ab*(d1/(d1-d3)))
	cp = p - c; d5 = dot ab cp; d6 = dot ac cp
	if d6 >= 0 and d5 <= d6 then return c
	vb = d5*d2 - d1*d6
	if vb <= 0 and d2 >= 0 and d6 <= 0 then return (a + ac*(d2/(d2-d6)))
	va = d3*d6 - d5*d4
	if va <= 0 and (d4-d3) >= 0 and (d5-d6) >= 0 then return (b + (c-b)*((d4-d3)/((d4-d3)+(d5-d6))))
	den = 1.0/(va+vb+vc)
	a + ab*(vb*den) + ac*(vc*den)
)

-- closest surface point to p -> #(point, normal) or undefined
fn rd_project p = (
	cnt = rd_rm.closestFace p
	if cnt == undefined or cnt == 0 then undefined else (
		f = rd_rm.getHitFace (rd_rm.getClosestHit())
		fc = getFace rd_mesh f
		q = rd_closestOnTri p (getVert rd_mesh fc.x) (getVert rd_mesh fc.y) (getVert rd_mesh fc.z)
		#(q, getFaceNormal rd_mesh f)
	)
)

-- ---------------------------------------------------------------- stroke helpers
fn rd_resample pts stepL = (
	if pts.count < 2 then return pts
	res = #(pts[1])
	acc = 0.0
	for i = 2 to pts.count do (
		a = pts[i-1]; b = pts[i]
		segL = distance a b
		if segL < 1e-6 do continue
		pos0 = 0.0
		while acc + (segL - pos0) >= stepL do (
			pos0 += stepL - acc
			append res (a + (b-a)*(pos0/segL))
			acc = 0.0
		)
		acc += segL - pos0
	)
	if distance res[res.count] pts[pts.count] > stepL*0.3 then append res pts[pts.count] else res[res.count] = pts[pts.count]
	res
)

fn rd_smoothStroke pts iters = (
	for it = 1 to iters do (
		if pts.count < 3 do exit
		np = #(pts[1])
		for i = 2 to pts.count-1 do append np ((pts[i-1] + pts[i]*2 + pts[i+1]) / 4.0)
		append np pts[pts.count]
		pts = np
	)
	pts
)

fn rd_ensureLines = (
	if rd_linesNode == undefined or not isValidNode rd_linesNode do (
		nm = (if rd_target != undefined then rd_target.name else "Retopo") + "_RetopoLines"
		rd_linesNode = getNodeByName nm
		if rd_linesNode == undefined do (
			rd_linesNode = SplineShape name:nm wirecolor:(color 255 160 0)
			rd_linesNode.render_displayRenderMesh = false
		)
	)
	rd_linesNode
)

fn rd_addStroke = (
	if rd_curPts.count < 2 then return false
	pts = rd_resample rd_curPts rd_stepLen
	pts = rd_smoothStroke pts rd_smoothIt
	-- back onto the surface + offset so the line stays visible
	pts = for p in pts collect (
		h = rd_project p
		if h == undefined then p else (h[1] + h[2]*rd_offsetLen)
	)
	if pts.count < 2 then return false
	sh = rd_ensureLines()
	s = addNewSpline sh
	for p in pts do addKnot sh s #corner #line p
	updateShape sh
	true
)

-- live preview of the stroke being drawn
fn rd_drawCallback = (
	if rd_drawing and rd_curPts.count > 1 do (
		gw.setTransform (matrix3 1)
		gw.setColor #line (color 255 220 0)
		gw.polyline rd_curPts false
		gw.enlargeUpdateRect #whole
		gw.updateScreen()
	)
)

fn rd_hitFromView vp = (
	r = mapScreenToWorldRay vp
	h = rd_rayHit r.pos r.dir
	if h != undefined do (
		append rd_curPts (h[1] + h[2]*rd_offsetLen)
		append rd_curNrm h[2]
	)
	h
)

fn rd_setStatus txt = (
	try (if RetopoDraw_Rollout != undefined and RetopoDraw_Rollout.open do RetopoDraw_Rollout.lblStat.text = txt) catch()
)

-- rebuild polygons right after the lines changed (if auto mode is on)
fn rd_autoRebuild = (
	if rd_autoBuild and rd_targetOk() do rd_setStatus (rd_build auto:true)
)

fn rd_beginStroke = (rd_curPts = #(); rd_curNrm = #(); rd_drawing = true)
fn rd_endStroke = (
	if rd_drawing do (
		rd_drawing = false
		-- line + rebuilt polygons are one undo step: Ctrl+Z removes both
		undo "RetopoDraw line" on (
			if rd_addStroke() do rd_autoRebuild()
		)
		rd_curPts = #(); rd_curNrm = #()
		completeRedraw()
	)
)

tool RetopoDraw_Tool prompt:"RetopoDraw: ЛКМ+тянуть — линия по поверхности, ПКМ — выход" (
	on start do (
		unregisterRedrawViewsCallback rd_drawCallback
		registerRedrawViewsCallback rd_drawCallback
	)
	on mousePoint clickno do (
		if not rd_drawing then (rd_beginStroke(); rd_hitFromView viewPoint)
		else (rd_hitFromView viewPoint; rd_endStroke())
	)
	on mouseMove clickno do (
		if rd_drawing do (
			rd_hitFromView viewPoint
			redrawViews()
		)
	)
	on freeMove do (if rd_drawing do rd_endStroke())
	on mouseAbort clickno do (rd_endStroke(); #stop)
	on stop do (
		rd_endStroke()
		unregisterRedrawViewsCallback rd_drawCallback
		if RetopoDraw_Rollout != undefined and RetopoDraw_Rollout.open do RetopoDraw_Rollout.ckbDraw.checked = false
		completeRedraw()
	)
)

-- ---------------------------------------------------------------- graph build
fn rd_cellKey p cell = (
	(floor (p.x/cell) as integer) as string + "_" + (floor (p.y/cell) as integer) as string + "_" + (floor (p.z/cell) as integer) as string
)

-- closest points between segments p1-q1 and p2-q2 -> #(s, t, dist)
fn rd_segSeg p1 q1 p2 q2 = (
	d1 = q1 - p1; d2 = q2 - p2; r = p1 - p2
	a = dot d1 d1; e = dot d2 d2; f = dot d2 r
	s = 0.0; t = 0.0
	if a <= 1e-9 and e <= 1e-9 then (s = 0.0; t = 0.0)
	else if a <= 1e-9 then (s = 0.0; t = amax 0.0 (amin 1.0 (f/e)))
	else (
		c = dot d1 r
		if e <= 1e-9 then (t = 0.0; s = amax 0.0 (amin 1.0 (-c/a)))
		else (
			b = dot d1 d2
			den = a*e - b*b
			s = if den > 1e-12 then amax 0.0 (amin 1.0 ((b*f - c*e)/den)) else 0.0
			t = (b*s + f)/e
			if t < 0.0 then (t = 0.0; s = amax 0.0 (amin 1.0 (-c/a)))
			else if t > 1.0 do (t = 1.0; s = amax 0.0 (amin 1.0 ((b - c)/a)))
		)
	)
	c1 = p1 + d1*s; c2 = p2 + d2*t
	#(s, t, distance c1 c2, (c1+c2)/2.0)
)

fn rd_readStrokes sh = (
	strokes = #()
	for s = 1 to numSplines sh do (
		nk = numKnots sh s
		if nk < 2 do continue
		pts = for k = 1 to nk collect getKnotPoint sh s k
		if isClosed sh s do append pts pts[1]
		append strokes pts
	)
	strokes
)

fn rd_dropResult = (
	doReplace = try (RetopoDraw_Rollout.chkReplace.checked) catch (true)
	if doReplace and rd_resultNode != undefined and isValidNode rd_resultNode do delete rd_resultNode
	if doReplace do rd_resultNode = undefined
)

fn rd_build auto:false = (
	if not rd_targetOk() then return "Сначала выберите поверхность (Pick surface)."
	sh = rd_ensureLines()
	strokes = rd_readStrokes sh
	if strokes.count < 2 then (
		if auto do rd_dropResult()
		return ("Линий: " + strokes.count as string + ". Нужно хотя бы 2 пересекающиеся линии.")
	)
	tol = rd_weldTol
	cell = tol*2.0

	-- 1. segments + spatial hash
	segA = #(); segB = #(); segS = #(); segI = #(); segL0 = #(); strokeLen = #()
	for si = 1 to strokes.count do (
		pts = strokes[si]
		acc = 0.0
		for i = 1 to pts.count-1 do (
			append segA pts[i]; append segB pts[i+1]; append segS si; append segI i; append segL0 acc
			acc += distance pts[i] pts[i+1]
		)
		append strokeLen acc
	)
	-- boxes grown by tol/2: two boxes overlap <=> segments may be closer than tol
	h = tol*0.5
	segLo = #(); segHi = #()
	grid = Dictionary #string
	for k = 1 to segA.count do (
		a = segA[k]; b = segB[k]
		lo = [amin a.x b.x, amin a.y b.y, amin a.z b.z] - [h,h,h]
		hi = [amax a.x b.x, amax a.y b.y, amax a.z b.z] + [h,h,h]
		append segLo lo; append segHi hi
		for ix = (floor (lo.x/cell)) as integer to (floor (hi.x/cell)) as integer do
		for iy = (floor (lo.y/cell)) as integer to (floor (hi.y/cell)) as integer do
		for iz = (floor (lo.z/cell)) as integer to (floor (hi.z/cell)) as integer do (
			key = ix as string + "_" + iy as string + "_" + iz as string
			if hasDictValue grid key then append (getDictValue grid key) k else putDictValue grid key #([ix,iy,iz], k)
		)
	)

	-- 2. candidate graph points: stroke ends + crossings/touches.  item = #(strokeIdx, param, pos, isCrossing)
	cand = #()
	for si = 1 to strokes.count do (
		pts = strokes[si]
		append cand #(si, 0.0, pts[1], false)
		append cand #(si, (pts.count-1) as float, pts[pts.count], false)
	)
	hits = #()
	for key in (GetDictKeys grid) do (
		lst = getDictValue grid key
		cc = lst[1]
		for i = 2 to lst.count-1 do (
			k1 = lst[i]; lo1 = segLo[k1]; hi1 = segHi[k1]; s1 = segS[k1]
			for j = i+1 to lst.count do (
				k2 = lst[j]; lo2 = segLo[k2]; hi2 = segHi[k2]
				-- boxes overlap?
				if lo1.x <= hi2.x and lo2.x <= hi1.x and lo1.y <= hi2.y and lo2.y <= hi1.y and lo1.z <= hi2.z and lo2.z <= hi1.z do (
					-- test the pair only in the cell that owns the overlap's min corner (no duplicates)
					ox = (floor ((amax lo1.x lo2.x)/cell)) as integer
					oy = (floor ((amax lo1.y lo2.y)/cell)) as integer
					oz = (floor ((amax lo1.z lo2.z)/cell)) as integer
					if ox == cc.x and oy == cc.y and oz == cc.z do (
						-- same line: ignore neighbouring pieces (and the seam of a closed loop)
						okPair = true
						if s1 == segS[k2] do (
							dl = abs(segL0[k1]-segL0[k2])
							dl = amin dl (strokeLen[s1] - dl)
							if dl < tol*4 do okPair = false
						)
						if okPair do (
							r = rd_segSeg segA[k1] segB[k1] segA[k2] segB[k2]
							if r[3] <= tol do append hits #(r[3], s1, (segI[k1]-1) + r[1], segS[k2], (segI[k2]-1) + r[2], r[4])
						)
					)
				)
			)
		)
	)

	-- one crossing gives many near-hits (neighbouring segment pairs):
	-- keep the closest hit per pair of lines within 2*tol
	fn rd_cmpHit a b = (if a[1] < b[1] then -1 else if a[1] > b[1] then 1 else 0)
	qsort hits rd_cmpHit
	kept = Dictionary #string
	for ht in hits do (
		pk = (amin ht[2] ht[4]) as string + "_" + (amax ht[2] ht[4]) as string
		lstK = if hasDictValue kept pk then getDictValue kept pk else (putDictValue kept pk #(); getDictValue kept pk)
		near = false
		for q in lstK while not near do (if distance q ht[6] < tol*2 do near = true)
		if not near do (
			append lstK ht[6]
			append cand #(ht[2], ht[3], ht[6], true)
			append cand #(ht[4], ht[5], ht[6], true)
		)
	)

	-- 3. cluster candidates -> graph vertices
	vPos = #(); vSum = #(); vCnt = #(); vCross = #{}; vSumX = #(); vCntX = #()
	cgrid = Dictionary #string
	candV = #()
	for c in cand do (
		p = c[3]
		found = 0; bestD = tol
		ccell = tol*2.0
		ix = (floor (p.x/ccell)) as integer; iy = (floor (p.y/ccell)) as integer; iz = (floor (p.z/ccell)) as integer
		for jx = (floor ((p.x-tol)/ccell)) as integer to (floor ((p.x+tol)/ccell)) as integer do
		for jy = (floor ((p.y-tol)/ccell)) as integer to (floor ((p.y+tol)/ccell)) as integer do
		for jz = (floor ((p.z-tol)/ccell)) as integer to (floor ((p.z+tol)/ccell)) as integer do (
			key = jx as string + "_" + jy as string + "_" + jz as string
			if hasDictValue cgrid key do for v in (getDictValue cgrid key) do (
				d = distance vPos[v] p
				if d <= bestD do (bestD = d; found = v)
			)
		)
		if found == 0 then (
			append vPos p; append vSum p; append vCnt 1
			found = vPos.count
			key = ix as string + "_" + iy as string + "_" + iz as string
			if hasDictValue cgrid key then append (getDictValue cgrid key) found else putDictValue cgrid key #(found)
		) else (
			vSum[found] += p; vCnt[found] += 1
		)
		if c[4] do (
			vCross[found] = true
			if vSumX[found] == undefined then (vSumX[found] = p; vCntX[found] = 1) else (vSumX[found] += p; vCntX[found] += 1)
		)
		append candV found
	)
	-- vertex position: crossings only if there are any (an overshooting line end must not pull it)
	for v = 1 to vPos.count do vPos[v] = if vSumX[v] != undefined then vSumX[v] / vCntX[v] else vSum[v] / vCnt[v]

	-- 4. edges along each stroke between consecutive graph vertices
	perStroke = for si = 1 to strokes.count collect #()
	for i = 1 to cand.count do append perStroke[cand[i][1]] #(cand[i][2], candV[i])
	fn rd_cmpT a b = (if a[1] < b[1] then -1 else if a[1] > b[1] then 1 else 0)
	nbr = for v = 1 to vPos.count collect #()
	edgeSeen = Dictionary #string
	for si = 1 to strokes.count do (
		lst = perStroke[si]
		qsort lst rd_cmpT
		prev = 0
		for it in lst do (
			v = it[2]
			if prev != 0 and v != prev do (
				ek = (amin prev v) as string + "_" + (amax prev v) as string
				if not hasDictValue edgeSeen ek do (
					putDictValue edgeSeen ek true
					append nbr[prev] v; append nbr[v] prev
				)
			)
			prev = v
		)
	)

	-- 5. prune dangling vertices (degree < 2)
	alive = #{1..vPos.count}
	changed = true
	while changed do (
		changed = false
		for v in (alive as array) do (
			deg = 0
			for w in nbr[v] where alive[w] do deg += 1
			if deg < 2 do (alive[v] = false; changed = true)
		)
	)
	-- dissolve line ends that are not junctions (e.g. seam of a closed line)
	for v in (alive as array) where not vCross[v] do (
		live = for w in nbr[v] where alive[w] collect w
		if live.count == 2 and live[1] != live[2] and (findItem nbr[live[1]] live[2]) == 0 do (
			a = live[1]; b = live[2]
			nbr[a][findItem nbr[a] v] = b
			nbr[b][findItem nbr[b] v] = a
			alive[v] = false
		)
	)

	-- 6. surface normals at vertices, sort neighbours by angle
	vNrm = #(); vSurf = #()
	for v = 1 to vPos.count do (
		h = if alive[v] then rd_project vPos[v] else undefined
		if h == undefined then (append vNrm (normalize (vPos[v] - rd_target.center)); append vSurf vPos[v]) else (append vNrm h[2]; append vSurf h[1])
	)
	fn rd_cmpA a b = (if a[1] < b[1] then -1 else if a[1] > b[1] then 1 else 0)
	order = #()
	for v = 1 to vPos.count do (
		lst = #()
		if alive[v] do (
			n = vNrm[v]
			up = if abs n.z < 0.9 then [0,0,1] else [1,0,0]
			ax = normalize (cross up n); ay = cross n ax
			for w in nbr[v] where alive[w] do (
				d = vPos[w] - vPos[v]
				append lst #(atan2 (dot d ay) (dot d ax), w)
			)
			qsort lst rd_cmpA
		)
		append order (for it in lst collect it[2])
	)

	-- 7. trace faces (half-edge walk, faces CCW around the surface normal)
	used = Dictionary #string
	faces = #()
	nSkipped = 0
	for u = 1 to vPos.count where alive[u] do for v in order[u] do (
		hk = u as string + "_" + v as string
		if hasDictValue used hk do continue
		loopV = #(); a = u; b = v; ok = true; guard = 0
		while ok do (
			putDictValue used (a as string + "_" + b as string) true
			append loopV a
			ob = order[b]
			idx = findItem ob a
			if idx == 0 or ob.count < 2 then ok = false else (
				prevI = if idx == 1 then ob.count else idx-1
				c = ob[prevI]
				a = b; b = c
				guard += 1
				if a == u and b == v do exit
				if guard > 64 do ok = false
			)
		)
		if not ok do (nSkipped += 1; continue)
		if loopV.count < 3 or loopV.count > rd_maxSides do (nSkipped += 1; continue)
		-- orientation: Newell normal vs surface normal
		nn = [0,0,0]; ns = [0,0,0]
		for i = 1 to loopV.count do (
			p = vPos[loopV[i]]; q = vPos[loopV[(mod i loopV.count) as integer + 1]]
			nn += [(p.y-q.y)*(p.z+q.z), (p.z-q.z)*(p.x+q.x), (p.x-q.x)*(p.y+q.y)]
			ns += vNrm[loopV[i]]
		)
		if (dot nn ns) <= 0 do (nSkipped += 1; continue)
		append faces loopV
	)
	if faces.count == 0 then (
		if auto do rd_dropResult()
		return ("Линий: " + strokes.count as string + ". Замкнутых ячеек пока нет — дорисуйте сетку.")
	)

	-- 8. build Editable Poly
	nm = rd_target.name + "_Retopo"
	doReplace = try (RetopoDraw_Rollout.chkReplace.checked) catch (true)
	if doReplace do (
		if rd_resultNode != undefined and isValidNode rd_resultNode do delete rd_resultNode
		old = getNodeByName nm
		if old != undefined do delete old
	)
	obj = convertToPoly (Plane length:1 width:1 lengthsegs:1 widthsegs:1)
	polyop.deleteFaces obj #{1..(polyop.getNumFaces obj)} delIsoVerts:true
	obj.name = if getNodeByName nm == undefined then nm else uniqueName nm
	obj.wirecolor = color 60 200 255
	remap = #()
	for f in faces do for v in f do (
		if remap[v] == undefined do (
			p = if rd_projectRes then vSurf[v] + vNrm[v]*rd_offsetLen else vPos[v]
			remap[v] = polyop.createVert obj p
		)
	)
	nFail = 0
	for f in faces do (
		r = polyop.createPolygon obj (for v in f collect remap[v])
		if r == undefined do nFail += 1
	)
	polyop.deleteIsoVerts obj
	rd_resultNode = obj
	if not auto do select obj
	cnt = #(0,0,0)
	for f = 1 to polyop.getNumFaces obj do (dg = polyop.getFaceDeg obj f; if dg == 3 then cnt[1] += 1 else if dg == 4 then cnt[2] += 1 else cnt[3] += 1)
	"Готово: " + obj.name + "  полигонов " + (polyop.getNumFaces obj) as string + " (quad " + cnt[2] as string + ", tri " + cnt[1] as string + ", n-gon " + cnt[3] as string + "), вершин " + (polyop.getNumVerts obj) as string + ", пропущено ячеек " + nSkipped as string + (if nFail > 0 then (", не создано " + nFail as string) else "")
)

-- ---------------------------------------------------------------- UI
try (destroyDialog RetopoDraw_Rollout) catch()
rollout RetopoDraw_Rollout "RetopoDraw" width:230 (
	group "Поверхность" (
		pickbutton pbTarget "Pick surface" width:200 autoDisplay:true
	)
	group "Рисование" (
		spinner spStep "Шаг линии" range:[0.01,1e6,rd_stepLen] type:#worldunits fieldwidth:60 align:#right
		spinner spOffset "Отступ от поверхности" range:[0,1e6,rd_offsetLen] type:#worldunits fieldwidth:60 align:#right
		spinner spSmooth "Сглаживание" range:[0,10,rd_smoothIt] type:#integer fieldwidth:60 align:#right
		checkbutton ckbDraw "Draw lines" width:200 height:30
		button btnUndo "Удалить последнюю линию" width:200
		button btnClear "Удалить все линии" width:200
	)
	group "Полигоны" (
		spinner spWeld "Snap distance" range:[0.001,1e6,rd_weldTol] type:#worldunits fieldwidth:60 align:#right
		spinner spSides "Max sides" range:[3,8,rd_maxSides] type:#integer fieldwidth:60 align:#right
		checkbox chkProject "Прижать к поверхности" checked:true
		checkbox chkReplace "Заменять прошлый результат" checked:true
		checkbox chkAuto "Строить автоматически" checked:rd_autoBuild
		button btnBuild "Build polygons" width:200 height:30
	)
	label lblStat "" width:210 height:48 align:#left

	fn syncParams = (
		rd_stepLen = spStep.value; rd_offsetLen = spOffset.value; rd_smoothIt = spSmooth.value
		rd_weldTol = spWeld.value; rd_maxSides = spSides.value; rd_projectRes = chkProject.checked
	)

	on pbTarget picked obj do (
		if superclassof obj != GeometryClass then (lblStat.text = "Нужен геометрический объект."; pbTarget.object = undefined) else (
			lblStat.text = "Подготовка поверхности..."
			rd_initTarget obj
			rd_linesNode = undefined
			d = length (obj.max - obj.min)
			spStep.value = d*0.004; spWeld.value = d*0.01; spOffset.value = d*0.0005
			syncParams()
			lblStat.text = "Поверхность: " + obj.name + " (" + (rd_mesh.numfaces as string) + " tris)"
		)
	)
	on ckbDraw changed st do (
		syncParams()
		if st then (
			if not rd_targetOk() then (lblStat.text = "Сначала Pick surface."; ckbDraw.checked = false)
			else (
				lblStat.text = "Рисуйте ЛКМ по модели. ПКМ — выход."
				startTool RetopoDraw_Tool
				ckbDraw.checked = false
				if not rd_autoBuild do
					lblStat.text = "Линий: " + (if rd_linesNode != undefined and isValidNode rd_linesNode then (numSplines rd_linesNode) as string else "0")
			)
		) else (try (stopTool RetopoDraw_Tool) catch())
	)
	on btnUndo pressed do (
		if rd_linesNode != undefined and isValidNode rd_linesNode and numSplines rd_linesNode > 0 do (
			undo "RetopoDraw remove line" on (
				deleteSpline rd_linesNode (numSplines rd_linesNode); updateShape rd_linesNode
				rd_autoRebuild()
			)
			if not rd_autoBuild do lblStat.text = "Линий: " + (numSplines rd_linesNode) as string
			completeRedraw()
		)
	)
	on btnClear pressed do (
		if rd_linesNode != undefined and isValidNode rd_linesNode do (
			if queryBox "Удалить все линии?" title:"RetopoDraw" do (
				undo "RetopoDraw clear" on (
					for s = numSplines rd_linesNode to 1 by -1 do deleteSpline rd_linesNode s
					updateShape rd_linesNode
					rd_autoRebuild()
				)
				if not rd_autoBuild do lblStat.text = "Линии удалены."
				completeRedraw()
			)
		)
	)
	on chkAuto changed st do (
		rd_autoBuild = st
		if st do (syncParams(); undo "RetopoDraw build" on (rd_autoRebuild()); completeRedraw())
	)
	-- rebuild when a polygon setting is entered (not on every spinner tick)
	on spWeld entered do (syncParams(); undo "RetopoDraw build" on (rd_autoRebuild()); completeRedraw())
	on spSides entered do (syncParams(); undo "RetopoDraw build" on (rd_autoRebuild()); completeRedraw())
	on btnBuild pressed do (
		syncParams()
		lblStat.text = "Строю..."
		res = undo "RetopoDraw build" on (rd_build())
		lblStat.text = res
		completeRedraw()
	)
	on spStep changed v do syncParams()
	on spOffset changed v do syncParams()
	on spSmooth changed v do syncParams()
	on spWeld changed v do syncParams()
	on spSides changed v do syncParams()
	on chkProject changed v do (syncParams(); undo "RetopoDraw build" on (rd_autoRebuild()); completeRedraw())
	on RetopoDraw_Rollout close do (
		try (stopTool RetopoDraw_Tool) catch()
		unregisterRedrawViewsCallback rd_drawCallback
	)
)
createDialog RetopoDraw_Rollout
