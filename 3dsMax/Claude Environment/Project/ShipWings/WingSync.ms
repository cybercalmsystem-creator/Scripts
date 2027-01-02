/*  WingSync.ms  —  створки wing и рычаги arm закрываются вместе с диафрагмой (сцена asteroid, 3ds Max 2027)

    Запуск: Scripting > Run Script. Нужны sp_02, wing_1..4, arm_1..8 и diaphragm_CTRL (Diaphragm.ms).
    Створки и рычаги должны стоять в раскрытом положении: локоть каждого рычага в плоскости "ось корабля - створка".

    Всё ведёт один параметр "Закрытие, %" у diaphragm_CTRL. Костей и вспомогательных объектов нет:
      wing_N        поворот вокруг своей петли;
      arm (внутр.)  поворот в гнезде корпуса;   arm (внешн.)  поворот в локте, дочерний к внутреннему.
    Углы рычага считаются по теореме косинусов, поэтому шар внешнего рычага всегда стоит в гнезде створки.
    Чтобы детали не резали друг друга, сетка чуть меняется: шары рычагов меньше на 0.05, шейка у плеча сдвинута к оси гнезда,
    чашки локтей повёрнуты к середине хода, пальцы петель короче, шар за wing_1 отодвинут назад.
    Запускать в кадре, где Закрытие = 0. Повторный запуск безопасен.
    Старый риг WingRig.ms (кости, петли, IK) удаляется.
*/
(
	global WingSync_Angle, WingSync_Info = ""
	WingSync_Info = ""
	local maxAngle = if WingSync_Angle == undefined then 25.2 else WingSync_Angle      -- поворот створки при 100 %, градусы
	local sets = #(#("wing_1", "arm_1", "arm_2"), #("wing_2", "arm_3", "arm_4"), #("wing_3", "arm_5", "arm_6"), #("wing_4", "arm_7", "arm_8"))
	local fwd = [0, -1, 0]                      -- куда смотрят створки
	local ballIn = 0.655, ballOut = 0.755, neck = 9.0      -- радиусы шаров (плечо и локоть, створка); ширина шейки (9 = не менять)
	local neckSide = -21.0                      -- передний край шейки у плеча, градусы от направления рычага: при закрытии не доходит до кромки гнезда
	local elbowCup = 48.5                       -- куда смотрит чашка локтя, градусы от направления внутреннего рычага

	-- the middle of a ball or a seat: least squares over the points
	fn middle v = (
		local c = [0,0,0], r, g, d, p, i
		for p in v do c += p; c /= v.count
		for i = 1 to 400 do (
			r = 0.0; for p in v do r += distance p c; r /= v.count
			g = [0,0,0]; for p in v do (d = distance p c; g += (p - c) * ((d - r) / d)); c += g / v.count
		)
		c
	)
	fn points o = (for i = 1 to polyop.getNumVerts o.baseObject collect polyop.getVert o.baseObject i node:o)
	fn turnOnly m = (local t = copy m; t.row4 = [0,0,0]; orthogonalize t; t)
	fn flat p o u f = [dot (p - o) u, dot (p - o) f]
	fn num v = formattedPrint (v as float) format:".6f"

	-- a ball of the radius r round the joint j, and a cone for the neck behind it
	fn slim o j r reach ax neck = (
		local b = o.baseObject, i, p, q, d, h, side
		for i = 1 to polyop.getNumVerts b do (
			p = polyop.getVert b i node:o; q = p; d = distance p j
			if d < reach do q = j + (p - j) * (amin 1.0 (r / d))
			if d < 1.6 do (
				h = dot (q - j) ax; side = (q - j) - ax * h
				if h > 0.35 and length side > neck * h do q = j + ax * h + side * (neck * h / length side)
			)
			if distance p q > 1e-4 do polyop.setVert b #{i} q node:o
		)
	)

	-- turns the pivot to the axes n, the model stays where it is
	fn turnPivot o n = (
		local p0 = points o, k = (turnOnly o.transform) * inverse n, pos = o.objectOffsetPos, rot = o.objectOffsetRot, spot = o.pos, d, p1, i, way
		local old = o.transform
		for way = 1 to 2 do (
			local m = copy n; m.row4 = spot; o.transform = m
			o.objectOffsetPos = pos * k
			o.objectOffsetRot = if way == 1 then rot * (k.rotationpart) else rot * (inverse k.rotationpart)
			p1 = points o; d = 0.0; for i = 1 to p0.count do d = amax d (distance p0[i] p1[i])
			if d < 0.005 do exit
		)
		d
	)

	-- rotation about the own Z (an expression of c, degrees); X and Y keep the constant tilt (order ZXY)
	fn drive o expr src = (
		local rel = turnOnly (if o.parent == undefined then o.transform else o.transform * inverse o.parent.transform)
		local tx = asin (amax -1.0 (amin 1.0 -rel.row3.y)), ty = atan2 rel.row3.x rel.row3.z
		local rest = rel * inverse ((rotateXMatrix tx) * (rotateYMatrix ty)), tz = atan2 rest.row1.y rest.row1.x
		o.rotation.controller = Euler_XYZ()
		local e = o.rotation.controller, k
		for k = 1 to 3 do e[k].controller = Bezier_Float()
		e.axisOrder = 5; e[2].value = tx; e[3].value = ty
		local ex = Float_Expression()
		ex.AddScalarTarget "c" src
		ex.SetExpression ("degToRad(" + num tz + " + " + expr + ")")
		e[1].controller = ex
	)

	-- small gaps on the body; every value is absolute, so a second run changes nothing
	fn bodyGaps body sets fwd pin pinEnd ballBack = (
		local b = body.baseObject, n = polyop.getNumVerts b, left = #{1..polyop.getNumFaces b}, elems = #(), i, s, e, m
		local w = points body
		while not left.isEmpty do (
			local f = polyop.getElementsUsingFace b #{(left as array)[1]}
			left -= f; append elems (polyop.getVertsUsingFace b f)
		)
		-- the ball behind the hinge of wing_1
		for e in elems where e.numberset == 129 do (
			m = [0,0,0]; for i in e do m += w[i]; m /= 129.0
			local back = ballBack + (dot (m - body.pos) fwd)
			for i in e do polyop.setVert b #{i} (w[i] - fwd * back) node:body
		)
		for s in sets do (
			local wing = getNodeByName s[1], j = (getNodeByName s[2]).pos, u = wing.pos - body.pos
			u = normalize (u - fwd * (dot u fwd)); local t = normalize (cross u fwd)
			-- the ends of the hinge pins
			for i = 1 to n do (
				local v = w[i] - wing.pos, side = dot v t, o = v - t * side, r = length o
				if abs side > 2.8 and abs side < 2.95 and r < 0.57 do
					polyop.setVert b #{i} (wing.pos + t * (pinEnd * (if side > 0 then 1 else -1)) + o * (if r > 0.1 then pin / r else 1.0)) node:body
			)
		)
	)

	-- one wing with its two arms
	fn rigOne s body src fwd maxAngle ballIn ballOut neck elbowCup neckSide = (
		local wing = getNodeByName s[1], a = getNodeByName s[2], b = getNodeByName s[3]
		local u = wing.pos - body.pos; u = normalize (u - fwd * (dot u fwd))
		local t = normalize (cross u fwd)                     -- turning round it by + brings the wing to the middle
		local v = points b, far = 0.0, p
		for p in v do far = amax far (distance p b.pos)
		local near = for p in v where distance p b.pos > far - 1.07 collect p
		local ball = middle near
		near = for p in points wing where distance p ball < 0.9 collect p
		local seat = middle near
		slim a a.pos ballIn 0.76 (normalize (b.pos - a.pos)) 9.0
		slim b b.pos ballIn 0.76 (normalize (ball - b.pos)) neck
		slim b ball ballOut 0.84 (normalize (b.pos - ball)) neck

		-- the cup at the elbow looks to the middle of the travel of the outer arm
		local cup = #{}, m = [0,0,0], i, w = points a
		for i = 1 to w.count where distance w[i] b.pos < 0.97 do (cup[i] = true; m -= w[i] - b.pos)
		local turn = (atan2 (dot m u) (dot m fwd)) - (atan2 (dot (b.pos - a.pos) u) (dot (b.pos - a.pos) fwd)) - elbowCup
		for i in cup do (
			p = w[i] - b.pos
			polyop.setVert a.baseObject #{i} (b.pos + p * cos turn + (cross t p) * sin turn + t * ((dot t p) * (1 - cos turn))) node:a
		)

		-- the neck at the shoulder is bent to the axis of the seat, so it does not reach the rim when the arm turns forward
		w = points a
		local dir = atan2 (dot (b.pos - a.pos) u) (dot (b.pos - a.pos) fwd), low = 1e9, high = -1e9, g, d
		for q in w do (
			p = q - a.pos; d = length p
			if d > 0.75 and d < 0.95 do (g = (atan2 (dot p u) (dot p fwd)) - dir; low = amin low g; high = amax high g)
		)
		if neckSide - low > 0.5 do for i = 1 to w.count do (
			p = w[i] - a.pos; d = length p
			if d > 0.75 and d < 1.5 do (
				g = (atan2 (dot p u) (dot p fwd)) - dir
				turn = (low - neckSide) * (amin 1.0 ((1.5 - d) / 0.6)) * (1 - 0.5 * (amax 0.0 (amin 1.0 ((g - low) / (high - low)))))
				polyop.setVert a.baseObject #{i} (a.pos + p * cos turn + (cross t p) * sin turn + t * ((dot t p) * (1 - cos turn))) node:a
			)
		)

		-- the plane of the arm: u (out) and f (forward), from the hinge
		local h = flat wing.pos a.pos u fwd, q = flat seat wing.pos u fwd, e0 = flat b.pos a.pos u fwd, e1 = flat ball b.pos u fwd
		local l1 = length e0, l2 = length e1, a0 = atan2 e0.x e0.y, b0 = (atan2 e1.x e1.y) - a0
		local th = "(c*" + num (maxAngle / 100) + ")"
		local x = "(" + num h.x + "+" + num q.x + "*cos" + th + "-" + num q.y + "*sin" + th + ")"
		local y = "(" + num h.y + "+" + num q.y + "*cos" + th + "+" + num q.x + "*sin" + th + ")"
		local d2 = "(" + x + "*" + x + "+" + y + "*" + y + ")"
		local inner = "atan(" + x + "/" + y + ")-acos((" + d2 + "+" + num (l1 * l1 - l2 * l2) + ")/(2*" + num l1 + "*sqrt" + d2 + "))-(" + num a0 + ")"
		local outer = "acos((" + d2 + "-" + num (l1 * l1 + l2 * l2) + ")/" + num (2 * l1 * l2) + ")-(" + num b0 + ")"

		local axes = matrix3 u fwd (cross u fwd) [0,0,0]      -- Z = t
		local info = "", o, d
		for o in #(wing, a, b) do (d = turnPivot o axes; if d > 0.005 do info += o.name + ": ось не повернулась, " + d as string + "; ")
		wing.parent = body; a.parent = body; b.parent = a
		drive wing th src
		-- the angle grows outwards, so it turns against t
		drive a ("-(" + inner + ")") src
		drive b ("-(" + outer + ")") src
		for o in #(wing, a, b) do setTransformLockFlags o #all      -- a part turned by hand would leave the mechanism
		info + s[1] + ": рычаг " + num l1 + " + " + num l2 + ", гнездо-шар " + num (distance ball seat) + "\n"
	)

	local body = $sp_02, ctl = $diaphragm_CTRL, missing = #(), s, n, k
	if body == undefined do append missing "sp_02"
	if ctl == undefined do append missing "diaphragm_CTRL"
	for s in sets do for n in s where getNodeByName n == undefined do append missing n
	if missing.count > 0 then WingSync_Info = "не найдены объекты: " + missing as string
	else if abs ctl.baseObject.closing > 0.001 then WingSync_Info = "поставьте кадр, где Закрытие = 0 (створки раскрыты), и запустите ещё раз"
	else with animate off (
		local src = ctl.baseObject.closing.controller
		if src == undefined do (ctl.baseObject.closing.controller = Bezier_Float(); src = ctl.baseObject.closing.controller)
		-- free the parts where they stand now (also after an earlier run of this script)
		local parts = #(), places = #()
		for s in sets do for n in s do append parts (getNodeByName n)
		places = for o in parts collect o.transform
		for o in parts do (setTransformLockFlags o #none; o.parent = undefined)
		for k = 1 to parts.count do (parts[k].transform.controller = prs(); parts[k].rotation.controller = Linear_Rotation(); parts[k].transform = places[k])
		local old = #()
		for s in sets do for n in #("_bone_A", "_bone_B", "_bone_end", "_IK", "_hinge", "_base") do (local o = getNodeByName (s[1] + n); if o != undefined do append old o)
		delete old
		bodyGaps body sets fwd 0.51 2.84 5.086
		for s in sets do WingSync_Info += rigOne s body src fwd maxAngle ballIn ballOut neck elbowCup neckSide
	)
	redrawViews()
	WingSync_Info
)
