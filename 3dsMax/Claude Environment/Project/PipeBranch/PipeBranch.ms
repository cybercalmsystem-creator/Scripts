/*  PipeBranch.ms  —  разветвление трубы или провода на три конца (3ds Max 2022+)

    Как пользоваться:
      1. Scripting > Run Script -> откроется окно "Разветвление трубы".
      2. Задать три конца, одним из двух способов:
         "Указать 3 точки"      — три щелчка в окне проекции. Работает привязка (S). Без привязки точка ложится
                                  на поверхность под курсором, а в пустоте — на глубину ближайшего видимого объекта.
         "Из выделенного"       — выделить 3 трубы (Editable Poly с открытым концом), 3 сплайна или 3 любых объекта.
                                  Берутся ближние друг к другу концы, их направление, радиус и число граней.
      3. Двигать точки <имя>_P1, _P2, _P3 (концы) и _C (стык): сетка сразу перестраивается.
         Повернуть точку конца — труба изогнётся: конец смотрит по синей оси Z точки.
      4. "Убрать точки" — закончить: останется обычный Editable Poly. Пока точки на месте, объект можно
         выделить, снова открыть окно и продолжить правку.

    Сетка: одни четырёхугольники, UV в канале 1. Крышки концов — по галочке.
*/

global PipeBranch_Tool
global PipeBranch_Rollout
try (destroyDialog PipeBranch_Rollout) catch()

struct PipeBranch_Struct (
	node = undefined,                 -- the branch
	pts = #(),                        -- its helpers: ends 1..3, centre 4 (children of the node)
	sides = 8, segs = 0, bend = 0.4, caps = false, main = false, autoC = true,
	radius = #(1.0, 1.0, 1.0),
	zfix = #(false, false, false),    -- the end looks along the Z axis of its helper
	xfix = #(false, false, false),    -- and its first vertex lies on the X axis (mouth of an existing pipe)
	lastC = undefined, lastZ = #(undefined, undefined, undefined), sig = "", info = "",

	fn unit v = (local l = length v; if l < 1e-9 then [0,0,0] else v / l),
	fn alive = (node != undefined and isValidNode node and pts.count == 4 and (for p in pts where not isValidNode p collect p).count == 0),
	fn bez a b c d t = (local u = 1.0 - t; a*(u*u*u) + b*(3*u*u*t) + c*(3*u*t*t) + d*(t*t*t)),
	fn rot v ax ang = (v * cos ang + (cross ax v) * sin ang + ax * ((dot ax v) * (1.0 - cos ang))),

	-- where the pipes meet if the user has not moved the centre
	fn autoCentre p = (
		if not main then (p[1] + p[2] + p[3]) / 3.0 else (
			local ab = p[2] - p[1], l2 = dot ab ab
			p[1] + ab * (if l2 < 1e-9 then 0.5 else amax 0.15 (amin 0.85 ((dot (p[3] - p[1]) ab) / l2)))
		)
	),

	-- everything is in the space of the node. p: three ends, z: their directions outwards or undefined, x: the way to their first vertex or undefined.
	-- returns #(verts, quads, caps, uv verts, uv quads, uv caps, tangents of the ends) or a text of what is wrong
	fn compute p c z x = (
		local r = if main then (radius[1] + radius[2]) * 0.5 else (radius[1] + radius[2] + radius[3]) / 3.0
		local n = sides, m = sides / 2, u = #(), e = #(), i, j, k
		for i = 1 to 3 do (if distance p[i] c < r * 0.5 do return ("Точка P" + i as string + " слишком близко к стыку"); append u (unit (p[i] - c)))
		if main do (
			local a = unit (u[1] - u[2]); if length a < 0.5 do return "Точки 1 и 2 лежат по одну сторону от стыка"
			u[1] = a; u[2] = -a
		)
		-- the plane of the joint
		local nn = if main then cross u[1] u[3] else (cross u[1] u[2]) + (cross u[2] u[3]) + (cross u[3] u[1])
		if length nn < 0.02 do return "Концы направлены в одну сторону: раздвиньте точки"
		nn = unit nn
		for i = 1 to 3 do (local q = u[i] - nn * (dot u[i] nn); if length q < 0.02 do return "Концы направлены в одну сторону: раздвиньте точки"; append e (unit q))
		-- the pipes in turn round the joint; between two neighbours the way of their seam
		local ex = e[1], ey = cross nn e[1]
		local ang = for i = 1 to 3 collect (local a = atan2 (dot e[i] ey) (dot e[i] ex); if a < -1e-3 then a + 360 else amax a 0.0)
		local ord = if ang[2] < ang[3] then #(1, 2, 3) else #(1, 3, 2)
		local gap = #(ang[ord[2]], ang[ord[3]] - ang[ord[2]], 360 - ang[ord[3]])
		if amin gap < 12 do return "Угол между концами слишком острый"
		local seam = #(), far = #()
		for k = 1 to 3 do (
			append seam (rot e[ord[k]] nn (gap[k] * 0.5))
			local d = r / (amax 0.05 (sin (gap[k] * 0.5)))
			append far (if gap[k] > 180 then amin d (r * 1.1) else amin d (r * 3.0))
		)
		local V = #(c + nn * r, c - nn * r), arc = #()
		for k = 1 to 3 do (
			local ids = #(1)
			for j = 1 to m - 1 do (local a = 180.0 * j / m; append V (c + nn * (r * cos a) + seam[k] * (far[k] * sin a)); append ids V.count)
			append ids 2; append arc ids
		)
		local F = #(), CF = #(), TV = #(), TF = #(), TCF = #(), tang = #(undefined, undefined, undefined), longest = 0
		for k = 1 to 3 do (
			local b = ord[k], a1 = arc[k], a2 = arc[if k == 1 then 3 else k - 1]
			local ring = (for j = 1 to m collect a1[j]) + (for j = m + 1 to 2 by -1 collect a2[j])      -- top, left side, bottom, right side
			local t0 = e[b], len0 = distance p[b] c, h = len0 * bend
			local p1 = c + t0 * h, tEnd = if z[b] != undefined then z[b] else unit (p[b] - p1)
			local p2 = p[b] - tEnd * (if z[b] != undefined then h else h * 0.6)
			tang[b] = tEnd
			-- the middle line with a frame that does not twist
			local S = 48, L = #(0.0), P0 = #(c), T = #(t0), U0 = #(nn)
			for i = 1 to S do (
				local q = bez c p1 p2 p[b] (i as float / S), was = P0[i], tt = if i == S then tEnd else unit ((bez c p1 p2 p[b] ((i + 0.5) / S)) - (bez c p1 p2 p[b] ((i - 0.5) / S)))
				if length tt < 0.5 do tt = T[i]
				local up = U0[i] - tt * (dot U0[i] tt); if length up < 1e-4 do up = U0[i]
				append P0 q; append L (L[i] + distance q was); append T tt; append U0 (unit up)
			)
			local full = L[S + 1], reach = 0.0
			for id in ring do reach = amax reach (dot (V[id] - c) t0)
			local s0 = amin (reach + r * 0.45) (full * 0.7), rEnd = radius[b], step = 2 * pi * (amin r rEnd) / n * 1.5
			local cnt = if segs > 0 then segs else amax 1 (amin 200 (ceil ((full - s0) / step) as integer))
			longest = amax longest cnt
			-- the end turns a little to meet the vertices of the pipe it joins
			local turn = 0.0
			if x[b] != undefined do (
				local up = U0[S + 1], lf = cross up tEnd, w = 360.0 / n
				turn = mod (atan2 (dot x[b] lf) (dot x[b] up)) w; if turn < 0 do turn += w; if turn > w * 0.5 do turn -= w
			)
			local tv0 = TV.count, prev = ring, around = 2 * pi * r
			for j = 0 to n do append TV [j as float / n + k - 1, (dot (V[ring[(mod j n) as integer + 1]] - c) t0) / around, 0]
			local seg = 1
			for i = 0 to cnt do (
				local d = s0 + (full - s0) * i / cnt; if i == cnt do d = full
				while seg < S and L[seg + 1] < d do seg += 1
				local g = (d - L[seg]) / (amax 1e-9 (L[seg + 1] - L[seg])); g = amax 0.0 (amin 1.0 g)
				local q = if i == cnt then p[b] else P0[seg] + (P0[seg + 1] - P0[seg]) * g
				local tt = if i == cnt then tEnd else unit (T[seg] + (T[seg + 1] - T[seg]) * g), up = U0[seg] + (U0[seg + 1] - U0[seg]) * g
				up = unit (up - tt * (dot up tt)); local lf = cross up tt
				local w = amin 1.0 ((d - s0) / (amin (r * 2.5) (amax 1e-6 (full - s0)))); w = w * w * (3 - 2 * w)      -- the radius changes near the joint
				local rr = r + (rEnd - r) * w, tw = turn * d / full, now = #()
				for j = 0 to n - 1 do (local a = 360.0 * j / n + tw; append V (q + up * (rr * cos a) + lf * (rr * sin a)); append now V.count)
				for j = 0 to n do append TV [j as float / n + k - 1, d / around, 0]
				local ta = tv0 + (n + 1) * i, tb = ta + n + 1
				for j = 1 to n do (local j2 = if j == n then 1 else j + 1; append F #(prev[j], now[j], now[j2], prev[j2]); append TF #(ta + j, tb + j, tb + j + 1, ta + j + 1))
				prev = now
			)
			if caps do (append CF (for j = n to 1 by -1 collect prev[j]); append TCF (for j = n - 1 to 0 by -1 collect (append TV [0.5 + 0.5 * cos (360.0 * j / n), 0.5 + 0.5 * sin (360.0 * j / n), 0]; TV.count)))
		)
		#(V, F, CF, TV, TF, TCF, tang)
	),

	-- a new Editable Poly out of these figures
	fn make d = (
		local tri = #(), tt = #(), V = d[1], nq = d[2].count
		for f in d[2] do (append tri [f[1], f[2], f[3]]; append tri [f[1], f[3], f[4]])
		for f in d[5] do (append tt [f[1], f[2], f[3]]; append tt [f[1], f[3], f[4]])
		for i = 1 to d[3].count do (local f = d[3][i], g = d[6][i]; for j = 2 to f.count - 1 do (append tri [f[1], f[j], f[j + 1]]; append tt [g[1], g[j], g[j + 1]]))
		local o = mesh vertices:V faces:tri, ms = o.mesh
		setNumTVerts ms d[4].count; for i = 1 to d[4].count do setTVert ms i d[4][i]
		buildTVFaces ms; for i = 1 to tt.count do setTVFace ms i tt[i]
		for i = 1 to nq do (
			local a = i * 2 - 1
			setEdgeVis ms a 1 true; setEdgeVis ms a 2 true; setEdgeVis ms a 3 false
			setEdgeVis ms (a + 1) 1 false; setEdgeVis ms (a + 1) 2 true; setEdgeVis ms (a + 1) 3 true
			setFaceSmoothGroup ms a 1; setFaceSmoothGroup ms (a + 1) 1; setFaceMatID ms a 1; setFaceMatID ms (a + 1) 1
		)
		local i = nq * 2
		for f in d[3] do for j = 2 to f.count - 1 do (
			i += 1; setEdgeVis ms i 1 (j == 2); setEdgeVis ms i 2 true; setEdgeVis ms i 3 (j == f.count - 1); setFaceSmoothGroup ms i 2; setFaceMatID ms i 1
		)
		update o; convertToPoly o; o
	),

	fn save = if alive() do (
		local s = stringstream ""
		format "% % % % % % % % % % % % % % %" sides segs bend caps main autoC radius[1] radius[2] radius[3] zfix[1] zfix[2] zfix[3] xfix[1] xfix[2] xfix[3] to:s
		setUserProp node "PipeBranch" (s as string)
	),

	fn localTM h = (h.transform * inverse node.objectTransform),
	fn signature = (local s = ""; for h in pts do (local m = localTM h; s += (m.row1 as string) + (m.row3 as string) + (m.row4 as string)); s),

	-- the mesh anew from the helpers; false when it cannot be made (the reason is in info)
	fn renewMesh = (
		local ok = false
		local tm = for h in pts collect localTM h, p = for i = 1 to 3 collect tm[i].row4
		-- a centre moved by hand stays where it is, an end turned by hand keeps its direction
		if autoC and lastC != undefined and distance tm[4].row4 lastC > 1e-3 * (amax radius) do autoC = false
		for i = 1 to 3 where not zfix[i] and lastZ[i] != undefined do if dot (unit tm[i].row3) lastZ[i] < 0.99995 do zfix[i] = true
		local c = if autoC then autoCentre p else tm[4].row4
		local z = for i = 1 to 3 collect (if zfix[i] then unit tm[i].row3 else undefined), x = for i = 1 to 3 collect (if xfix[i] then unit tm[i].row1 else undefined)
		local d = compute p c z x
		if classof d == String then info = d else (
			local o = make d
			node.baseObject = o.baseObject; delete o
			ok = true; info = (d[2].count + d[3].count) as string + " полигонов, " + d[1].count as string + " вершин"
			if autoC do (local w = pts[4].transform; w.row4 = c * node.objectTransform; pts[4].transform = w; lastC = (localTM pts[4]).row4)
			-- the free ends show where they look; not while the mouse holds one of them
			if mouse.buttonStates[1] then lastZ = #(undefined, undefined, undefined) else (for i = 1 to 3 where not zfix[i] do (
				local w = matrixFromNormal d[7][i]; w.row4 = p[i]; pts[i].transform = w * node.objectTransform; lastZ[i] = unit (localTM pts[i]).row3
			))
			save()
		)
		sig = signature()
		ok
	),
	fn rebuild = (
		if not alive() do return false
		local ok = false; theHold.Suspend(); try (ok = renewMesh()) catch (info = "Ошибка: " + getCurrentException()); theHold.Resume(); ok
	),

	-- the object and its four helpers
	fn place d ends p c = (
		local o = make d; o.name = uniqueName "PipeBranch"; o.pos = c; o.wirecolor = color 200 125 30; node = o
		for i = 1 to 4 do (
			local h = Point size:((amax radius) * (if i == 4 then 1.5 else 3.0)) cross:(i == 4) axisTripod:(i < 4) box:true centermarker:false constantscreensize:false drawontop:true
			h.name = o.name + (if i == 4 then "_C" else "_P" + i as string); h.wirecolor = if i == 4 then color 255 220 0 else color 0 200 255
			if i == 4 then h.pos = c else (
				local z = d[7][i], w = matrixFromNormal z
				if ends[i][3] != undefined do (local x = unit (ends[i][3] - z * (dot ends[i][3] z)); w = matrix3 x (cross z x) z [0,0,0])
				w.row4 = p[i]; h.transform = w
			)
			h.parent = o; setUserProp h "PipeBranchPoint" i; append pts h
		)
	),

	-- ends: #(position, direction or undefined, first vertex direction or undefined, radius or undefined)
	fn create ends r = (
		node = undefined; pts = #(); zfix = #(false, false, false); xfix = #(false, false, false); lastC = undefined; lastZ = #(undefined, undefined, undefined); autoC = true
		for i = 1 to 3 do radius[i] = if ends[i][4] != undefined then ends[i][4] else r
		local p = #(), pz = #(), px = #(), p0 = #(), c, i
		for i = 1 to 3 do (append p ends[i][1]; append pz ends[i][2]; append px ends[i][3])
		c = autoCentre p
		for i = 1 to 3 do append p0 (p[i] - c)
		for i = 1 to 3 do (zfix[i] = ends[i][2] != undefined; xfix[i] = ends[i][3] != undefined)
		local d = compute p0 [0,0,0] pz px
		if classof d == String do (info = d; return false)
		theHold.Begin(); place d ends p c; theHold.Accept "Разветвление трубы"
		lastC = (localTM pts[4]).row4; for i = 1 to 3 do lastZ[i] = unit (localTM pts[i]).row3
		info = (d[2].count + d[3].count) as string + " полигонов, " + d[1].count as string + " вершин"; save(); sig = signature(); true
	),

	-- take up a branch that was made before: the object itself or one of its points
	fn load o = (
		if o != undefined and getUserProp o "PipeBranchPoint" != undefined do o = o.parent
		if o == undefined do return false
		local s = getUserProp o "PipeBranch", h = #(undefined, undefined, undefined, undefined); if s == undefined do return false
		for k in o.children do (local i = getUserProp k "PipeBranchPoint"; if i != undefined do h[i as integer] = k)
		if (for k in h where k == undefined collect k).count > 0 do return false
		local a = filterString (s as string) " "; if a.count != 15 do return false
		sides = a[1] as integer; segs = a[2] as integer; bend = a[3] as float; caps = a[4] == "true"; main = a[5] == "true"; autoC = a[6] == "true"
		for i = 1 to 3 do (radius[i] = a[6 + i] as float; zfix[i] = a[9 + i] == "true"; xfix[i] = a[12 + i] == "true")
		node = o; pts = h; lastC = (localTM h[4]).row4; for i = 1 to 3 do lastZ[i] = unit (localTM h[i]).row3; sig = signature(); true
	),

	-- open ends of an object: mouths of a poly, ends of a spline; else its pivot. #(position, direction for the branch, first vertex, radius, number of vertices)
	fn endsOf o = (
		local res = #()
		if superclassof o == shape and canConvertTo o SplineShape then (
			local t = copy o; convertToSplineShape t
			for s = 1 to numSplines t where not (isClosed t s) do for q in #(0.0, 1.0) do (
				local v = unit (tangentCurve3D t s q); append res #(interpCurve3D t s q, if q == 0.0 then v else -v, undefined, undefined, undefined)
			)
			delete t
		) else if superclassof o == GeometryClass and canConvertTo o Editable_Poly do (
			local t = copy o; convertToPoly t; local left = polyop.getOpenEdges t
			while not left.isEmpty do (
				local first = (left as array)[1], b = polyop.getBorderFromEdge t first, vs = #(), es = b as array, cur = (polyop.getEdgeVerts t es[1])[1], i
				while es.count > 0 do (      -- the vertices one after another
					local hit = 0; for i = 1 to es.count while hit == 0 do if findItem (polyop.getEdgeVerts t es[i]) cur > 0 do hit = i
					if hit == 0 then es = #() else (local ev = polyop.getEdgeVerts t es[hit]; append vs cur; cur = if ev[1] == cur then ev[2] else ev[1]; deleteItem es hit)
				)
				left -= b
				if vs.count >= 3 do (
					local w = for v in vs collect polyop.getVert t v node:t, c = [0,0,0], nn = [0,0,0], inner = [0,0,0], r = 0.0
					for q in w do c += q; c /= w.count
					for i = 1 to w.count do (nn += cross (w[i] - c) (w[if i == w.count then 1 else i + 1] - c); r += distance w[i] c)
					local fs = (polyop.getFacesUsingEdge t b) as array; for f in fs do inner += polyop.getFaceCenter t f node:t; inner /= fs.count
					nn = unit nn; if dot nn (inner - c) < 0 do nn = -nn
					append res #(c, nn, unit (w[1] - c), r / w.count, w.count)
				)
			)
			delete t
		)
		if res.count == 0 do append res #(o.pos, undefined, undefined, undefined, undefined)
		res
	),

	fn nearEnds sel = (
		local res = #()
		local all = for o in sel collect endsOf o
		if sel.count == 1 then res = all[1] else (
			-- of every pipe the end nearest to the other two
			local best = 1e30
			for a in all[1] do for b in all[2] do for c in all[3] do (local d = distance a[1] b[1] + distance b[1] c[1] + distance c[1] a[1]; if d < best do (best = d; res = #(a, b, c)))
		)
		res
	),

	fn fromSelection r = (
		local sel = for o in selection where getUserProp o "PipeBranchPoint" == undefined collect o, res = #()
		if sel.count != 3 and sel.count != 1 do (info = "Выделите 3 трубы, 3 сплайна или 3 объекта"; return false)
		theHold.Suspend(); try (res = nearEnds sel) catch (); theHold.Resume()
		if res.count != 3 do (info = "У объекта должно быть ровно 3 открытых конца"; return false)
		local cnt = for q in res where q[5] != undefined collect q[5]
		if cnt.count > 0 do (sides = cnt[1]; if mod sides 2 != 0 or sides < 4 do sides = amax 4 (sides + 1))
		for q in res where q[5] != sides do q[3] = undefined      -- other number of vertices: nothing to meet
		local good = create res r
		if good and (for q in cnt where q != sides collect q).count > 0 do info += ". Число граней у труб разное"
		good
	),

	-- a click into the void: the middle of the visible object nearest to the cursor gives the depth
	fn depthUnder ry = (
		local best = 1e30, res = undefined, away, miss
		for o in geometry where not o.isHiddenInVpt do (
			away = dot (o.center - ry.pos) ry.dir
			if away > 0 do (miss = (distance o.center (ry.pos + ry.dir * away)) / away; if miss < best do (best = miss; res = o.center))
		)
		res
	),

	fn pick3 r = (
		local got = #(), marks = #(), bad = false
		for i = 1 to 3 while not bad do (
			local q = if i == 1 then pickPoint prompt:"\nТочка 1 из 3" snap:#3D else pickPoint prompt:("\nТочка " + i as string + " из 3") snap:#3D rubberBand:got[1]
			if classof q != Point3 then bad = true else (
				if not (snapMode.active and snapMode.hit) do (
					local ry = mapScreenToWorldRay mouse.pos, hits = intersectRayScene ry, near = 1e30, found = undefined
					for h in hits where superclassof h[1] == GeometryClass and not h[1].isHiddenInVpt do (local d = distance h[2].pos ry.pos; if d < near do (near = d; found = h[2].pos))
					if found != undefined then q = found else (
						local level = if i > 1 then got[1] else depthUnder ry
						if level != undefined do (local nn = unit (inverse (viewport.getTM())).row3, k = dot ry.dir nn; if abs k > 1e-6 do q = ry.pos + ry.dir * ((dot (level - ry.pos) nn) / k))
					)
				)
				append got q; theHold.Suspend(); append marks (Point pos:q size:(r * 2) cross:true box:true wirecolor:(color 0 200 255)); theHold.Resume(); redrawViews()
			)
		)
		theHold.Suspend(); delete (for m in marks where isValidNode m collect m); theHold.Resume()
		if bad do (info = "Отменено"; return false)
		create (for q in got collect #(q, undefined, undefined, undefined)) r
	),

	fn finish = if alive() do (
		theHold.Begin(); delete pts; setUserProp node "PipeBranch" ""; theHold.Accept "Убрать точки разветвления"; select node; node = undefined; pts = #()
	)
)
PipeBranch_Tool = PipeBranch_Struct()

rollout PipeBranch_Rollout "Разветвление трубы" width:250 height:432 (
	group "Три конца" (
		button btnPick "Указать 3 точки" width:220 height:30 tooltip:"Три щелчка в окне проекции. Правая кнопка — отмена"
		button btnSel "Из выделенного" width:220 height:24 tooltip:"3 трубы с открытыми концами, 3 сплайна или 3 объекта"
	)
	group "Форма" (
		checkbox chkSame "Один радиус" checked:true across:2
		spinner spR1 "R1:" range:[0.0001,1e6,1.15] type:#worldUnits fieldWidth:62
		spinner spR2 "R2:" range:[0.0001,1e6,1.15] type:#worldUnits fieldWidth:62 enabled:false
		spinner spR3 "R3:" range:[0.0001,1e6,1.15] type:#worldUnits fieldWidth:62 enabled:false
		spinner spSides "Граней по кругу:" range:[4,64,8] type:#integer scale:2 fieldWidth:62
		spinner spSegs "Сегментов на ветку (0 = авто):" range:[0,200,0] type:#integer fieldWidth:42
		spinner spBend "Плавность изгиба:" range:[0.05,0.9,0.4] scale:0.01 fieldWidth:62
		checkbox chkMain "Прямая труба 1–2, отвод 3" tooltip:"Концы 1 и 2 идут одной линией, 3 — отвод от неё"
		checkbox chkCaps "Закрыть концы крышками"
	)
	group "Точки" (
		button btnCentre "Стык в середину" width:108 across:2 tooltip:"Вернуть стык на автоматическое место"
		button btnStraight "Выпрямить концы" width:108 tooltip:"Забыть повороты точек на концах"
		button btnDone "Убрать точки (закончить)" width:220 height:26
	)
	label lblInfo "" align:#left height:28 width:225
	timer clock interval:60

	local busy = false
	fn fill = (
		busy = true; local t = PipeBranch_Tool
		spR1.value = t.radius[1]; spR2.value = t.radius[2]; spR3.value = t.radius[3]; chkSame.checked = (t.radius[1] == t.radius[2] and t.radius[2] == t.radius[3]); spR2.enabled = spR3.enabled = not chkSame.checked
		spSides.value = t.sides; spSegs.value = t.segs; spBend.value = t.bend; chkMain.checked = t.main; chkCaps.checked = t.caps; lblInfo.text = t.info; busy = false
	)
	fn read = (
		local t = PipeBranch_Tool
		if chkSame.checked do (spR2.value = spR1.value; spR3.value = spR1.value)
		t.radius = #(spR1.value, spR2.value, spR3.value); local n = spSides.value; if mod n 2 != 0 do (n += 1; spSides.value = n); t.sides = n
		t.segs = spSegs.value; t.bend = spBend.value; t.main = chkMain.checked; t.caps = chkCaps.checked
	)
	fn renew = if not busy do (read(); if PipeBranch_Tool.alive() do (PipeBranch_Tool.rebuild(); lblInfo.text = PipeBranch_Tool.info; redrawViews()))
	fn made ok = (if ok do (max move; select PipeBranch_Tool.pts[3]); fill(); redrawViews())

	on PipeBranch_Rollout open do (if selection.count == 1 do if PipeBranch_Tool.load selection[1] do PipeBranch_Tool.info = "Продолжаем: " + PipeBranch_Tool.node.name; if PipeBranch_Tool.alive() then fill() else read())
	on btnPick pressed do (read(); made (PipeBranch_Tool.pick3 spR1.value))
	on btnSel pressed do (read(); made (PipeBranch_Tool.fromSelection spR1.value))
	on chkSame changed s do (spR2.enabled = spR3.enabled = not s; renew())
	on spR1 changed v do renew()
	on spR2 changed v do renew()
	on spR3 changed v do renew()
	on spSides changed v do renew()
	on spSegs changed v do renew()
	on spBend changed v do renew()
	on chkMain changed s do renew()
	on chkCaps changed s do renew()
	on btnCentre pressed do (PipeBranch_Tool.autoC = true; PipeBranch_Tool.lastC = undefined; renew())
	on btnStraight pressed do (PipeBranch_Tool.zfix = #(false, false, false); PipeBranch_Tool.xfix = #(false, false, false); PipeBranch_Tool.lastZ = #(undefined, undefined, undefined); renew())
	on btnDone pressed do (PipeBranch_Tool.finish(); lblInfo.text = "Готово: обычный Editable Poly"; redrawViews())
	on clock tick do (
		local t = PipeBranch_Tool
		if t.alive() do if t.signature() != t.sig or (not mouse.buttonStates[1] and findItem t.lastZ undefined > 0) do (t.rebuild(); lblInfo.text = t.info; redrawViews())
	)
)
createDialog PipeBranch_Rollout
