/*  BodyGap.ms  —  зазоры между корпусом sp_02 и подвижными створками / рычагами (сцена asteroid)

    Запускать после WingRig.ms, в кадре 0. Ставит на sp_02 один съёмный Edit Poly "body_gap":
      - шар за петлёй wing_1 отодвинут назад на 0.5;
      - четыре гнезда внутренних рычагов повёрнуты на 45° вперёд и чуть расширены внутри;
      - пальцы петель створок чуть тоньше.
    Модель под модификатором не меняется: удалить "body_gap" — и корпус прежний.
*/
(
	local bodyName = "sp_02", fwd = [0, -1, 0]
	local sets = #(#("wing_1", "arm_1"), #("wing_2", "arm_3"), #("wing_3", "arm_5"), #("wing_4", "arm_7"))
	local ballBack = 0.5, turn = 45.0, cup = 0.74, pin = 0.51

	fn bodyMoves body sets fwd ballBack turn cup pin = (
		local b = body.baseObject, n = polyop.getNumVerts b, moves = #(), left = #{1..polyop.getNumFaces b}, elems = #(), i, s
		local w = for i = 1 to n collect polyop.getVert b i node:body
		while not left.isEmpty do (
			local f = polyop.getElementsUsingFace b #{(left as array)[1]}
			left -= f; append elems (polyop.getVertsUsingFace b f)
		)
		for e in elems where e.numberset == 129 do for i in e do append moves #(i, -fwd * ballBack)
		for s in sets do (
			local wing = getNodeByName s[1], h = (getNodeByName s[2]).pos, u = wing.pos - body.pos
			u = normalize (u - fwd * (dot u fwd)); local t = normalize (cross u fwd)
			for e in elems where e.numberset == 64 do (
				local m = [0,0,0]; for i in e do m += w[i]; m /= 64.0
				if distance m h < 1.8 do for i in e do (
					local v = w[i] - h, d = length v; if d < 0.745 do v *= cup / d
					v = v * cos turn + (cross t v) * sin turn + t * ((dot t v) * (1 - cos turn))
					append moves #(i, h + v - w[i])
				)
			)
			for i = 1 to n do (
				local v = w[i] - wing.pos, side = dot v t, o = v - t * side
				if abs side > 2.8 and abs side < 2.95 and length o < 0.57 do (
					local q = o * (if length o > 0.1 then pin / length o else 1.0) + t * (side - 0.04 * (if side > 0 then 1 else -1))
					append moves #(i, q - v)
				)
			)
		)
		moves
	)

	local body = getNodeByName bodyName
	if body == undefined or (for s in sets where getNodeByName s[1] == undefined or getNodeByName s[2] == undefined collect s).count > 0 then messageBox "Не найдены sp_02, wing или arm." title:"Зазоры корпуса"
	else if (for m in body.modifiers where m.name == "body_gap" collect m).count > 0 then messageBox "Модификатор body_gap уже стоит." title:"Зазоры корпуса"
	else (
		sliderTime = 0
		local moves = bodyMoves body sets fwd ballBack turn cup pin, ep = Edit_Poly(), g, m
		ep.name = "body_gap"; max modify mode; select body; addModifier body ep; modPanel.setCurrentObject ep; subobjectLevel = 1
		-- the same shift for many vertices goes in one step
		local ball = #{}, back = -fwd * ballBack
		for m in moves where distance m[2] back < 1e-5 do ball[m[1]] = true
		fn shift ep verts v = (ep.SetSelection #Vertex #{}; ep.Select #Vertex verts; ep.SetOperation #Transform; in coordsys world ep.MoveSelection v; ep.Commit())
		with redraw off (
			if not ball.isEmpty do shift ep ball back
			for m in moves where not ball[m[1]] and length m[2] > 1e-4 do shift ep #{m[1]} m[2]
		)
		ep.SetSelection #Vertex #{}; subobjectLevel = 0
		if $wing_CTRL != undefined do select $wing_CTRL
		redrawViews()
		format "BodyGap: сдвинуто вершин %\n" moves.count
	)
)
