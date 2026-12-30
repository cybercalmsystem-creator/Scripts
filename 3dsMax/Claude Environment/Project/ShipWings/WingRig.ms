/*  WingRig.ms  —  риг рычагов arm и цикл закрытия / раскрытия створок wing (сцена asteroid, 3ds Max 2027)

    Запуск: Scripting > Run Script. Нужны объекты sp_02, wing_1..4, arm_1..8 в исходном (раскрытом) положении.

    Что создаётся:
      wing_CTRL             кольцо-управление, привязано к sp_02. Вкладка Modify: "Закрытие, %" и "Угол закрытия".
      wing_N_hinge          ось петли створки: сама створка привязана к ней.
      wing_N_bone_A, _B     две кости рычага: внутренний рычаг привязан к A, внешний к B.
      wing_N_IK             IK-цель (HI Solver) в гнезде створки: рычаг сам сгибается за створкой.
      joint_gap             съёмный Edit Poly на внешних рычагах: шарниры чуть тоньше, чтобы детали не резали друг друга.
    Рычаги отдельно анимировать не нужно: всё ведёт один параметр "Закрытие, %".
*/
(
	local bodyName = "sp_02"
	local sets = #(#("wing_1", "arm_1", "arm_2"), #("wing_2", "arm_3", "arm_4"), #("wing_3", "arm_5", "arm_6"), #("wing_4", "arm_7", "arm_8"))
	local maxAngle = 25.2                       -- больше нельзя: соседние створки коснутся друг друга
	local keysAt = #(#(0, 0), #(100, 100), #(120, 100), #(220, 0), #(240, 0))      -- кадр, закрытие в %
	local fwd = [0, -1, 0]                      -- куда смотрят створки

	-- the middle of the ball at the outer end of an arm: least squares over its vertices
	fn ballCentre arm elbow = (
		local v = #(), far = 0.0, i, c = [0,0,0], r, g, d
		for i = 1 to polyop.getNumVerts arm.baseObject do (local p = polyop.getVert arm.baseObject i node:arm; append v p; far = amax far (distance p elbow))
		v = for p in v where distance p elbow > far - 1.07 collect p
		for p in v do c += p; c /= v.count
		for i = 1 to 400 do (
			r = 0.0; for p in v do r += distance p c; r /= v.count
			g = [0,0,0]; for p in v do (d = distance p c; g += (p - c) * ((d - r) / d)); c += g / v.count
		)
		c
	)

	-- a removable Edit Poly on the outer arm: its balls get a little smaller and the neck thinner,
	-- so in the joints it does not cut into the inner arm and into the wing at any angle
	fn jointGap arm seat = (
		local b = arm.baseObject, n = polyop.getNumVerts b, e = arm.pos, ax = [0,0,0], i, p, q, d, h, side
		local was = for i = 1 to n collect polyop.getVert b i node:arm
		for p in was do (d = distance p e; if d > 0.8 and d < 1.4 do ax += p - e)
		ax = normalize ax
		local ep = Edit_Poly(); ep.name = "joint_gap"
		max modify mode; select arm; addModifier arm ep; modPanel.setCurrentObject ep; subobjectLevel = 1
		for i = 1 to n do (
			p = was[i]; q = p; d = distance p e
			if d < 0.725 do q = e + (p - e) * (0.655 / d)
			if d < 1.6 do (
				h = dot (q - e) ax; side = (q - e) - ax * h
				if h > 0.35 and length side > 0.68 * h do q = e + ax * h + side * (0.68 * h / length side)
			)
			d = distance p seat; if d < 0.83 do q = seat + (p - seat) * (0.76 / d)
			if distance p q > 1e-4 do (
				ep.SetSelection #Vertex #{}; ep.Select #Vertex #{i}; ep.SetOperation #Transform
				in coordsys world ep.MoveSelection (q - p); ep.Commit()
			)
		)
		ep.SetSelection #Vertex #{}; subobjectLevel = 0
	)

	local body = getNodeByName bodyName, missing = #(), s, n
	if body == undefined do append missing bodyName
	for s in sets do for n in s where getNodeByName n == undefined do append missing n
	if missing.count > 0 then messageBox ("Не найдены объекты: " + missing as string) title:"Риг створок"
	else if getNodeByName "wing_CTRL" != undefined then messageBox "Риг уже есть в сцене (wing_CTRL)." title:"Риг створок"
	else (
		local wingCA = attributes wingControl attribID:#(0x5a1c7e21, 0x3b9d4f60) (
			parameters main rollout:ro (
				closing type:#float ui:spClose default:0
				limit type:#float ui:spLimit default:25.2
			)
			rollout ro "Створки" (
				spinner spClose "Закрытие, %:" range:[0, 100, 0] type:#float
				spinner spLimit "Угол закрытия:" range:[0, 25.2, 25.2] type:#float tooltip:"Больше 25,2 нельзя: створки коснутся друг друга"
			)
		)
		local ctl = Circle radius:27 steps:12 name:"wing_CTRL" wirecolor:(color 255 210 0)
		ctl.transform = matrixFromNormal fwd; ctl.pos = body.pos - fwd * 18; ctl.renderable = false; ctl.parent = body
		custAttributes.add ctl.baseObject wingCA
		ctl.baseObject.limit.controller = bezier_float(); ctl.baseObject.limit = maxAngle
		ctl.baseObject.closing.controller = bezier_float()

		local rig = #(), k
		for k = 1 to sets.count do (
			local wing = getNodeByName sets[k][1], a = getNodeByName sets[k][2], b = getNodeByName sets[k][3], pre = sets[k][1]
			local u = wing.pos - body.pos; u = normalize (u - fwd * (dot u fwd))
			local t = normalize (cross u fwd)                     -- turning round it brings the wing to the middle
			local seat = ballCentre b b.pos

			local base = Point name:(pre + "_base") size:2 box:true cross:false wirecolor:(color 120 120 120)
			base.transform = matrix3 t fwd (cross t fwd) wing.pos; base.parent = ctl
			local hinge = Point name:(pre + "_hinge") size:4 box:false cross:true axisTripod:true wirecolor:(color 255 120 0)
			hinge.transform = base.transform; hinge.parent = base
			hinge.rotation.controller = Euler_XYZ()
			local ex = Float_Expression()
			hinge.rotation.controller.X_Rotation.controller = ex
			ex.AddScalarTarget "c" ctl.baseObject.closing.controller
			ex.AddScalarTarget "m" ctl.baseObject.limit.controller
			ex.SetExpression "degToRad(c * m / 100)"
			wing.parent = hinge

			local b1 = BoneSys.createBone a.pos b.pos t, b2 = BoneSys.createBone b.pos seat t, b3 = BoneSys.createBone seat (seat + normalize (seat - b.pos) * 0.4) t
			b1.name = pre + "_bone_A"; b2.name = pre + "_bone_B"; b3.name = pre + "_bone_end"
			for q in #(b1, b2, b3) do (q.width = q.height = 0.5; q.wirecolor = color 90 200 255; q.renderable = false)
			b3.parent = b2; b2.parent = b1; b1.parent = ctl
			local ik = IKSys.ikChain b1 b3 "IKHiSolver"
			ik.name = pre + "_IK"; ik.parent = hinge
			a.parent = b1; b.parent = b2
			join rig #(base, hinge, b1, b2, b3, ik)
		)
		animate on for q in keysAt do at time q[1] ctl.baseObject.closing = q[2]
		local cc = ctl.baseObject.closing.controller
		for q in cc.keys do (q.inTangentType = #flat; q.outTangentType = #flat)
		setBeforeORT cc #cycle; setAfterORT cc #cycle
		animationRange = interval keysAt[1][1] keysAt[keysAt.count][1]
		sliderTime = 0
		for k = 1 to sets.count do (local b = getNodeByName sets[k][3]; jointGap b (getNodeByName (sets[k][1] + "_bone_end")).pos)
		local la = LayerManager.newLayerFromName "wing_rig"; if la == undefined do la = LayerManager.getLayerFromName "wing_rig"
		for q in rig do la.addNode q
		la.on = false                               -- bones and helpers do not get in the way; the ring stays
		select ctl
		redrawViews()
	)
)
