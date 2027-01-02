/*  Diaphragm.ms  —  lowpoly диафрагма (ирисовый затвор): кольцо, 9 лепестков, закрытие и раскрытие (3ds Max 2027)

    Запуск: Scripting > Run Script. Модель появляется в начале координат, лицом к виду Front.
    Повторный запуск пересоздаёт модель: удаляет только объекты diaphragm_* в слое diaphragm.

    Что создаётся (слой diaphragm):
      diaphragm_CTRL          кольцо-управление, двигает всю модель. Вкладка Modify: "Закрытие, %" (0 = открыто, 100 = закрыто).
      diaphragm_ring          корпус.
      diaphragm_pin_1..9      оси лепестков, привязаны к корпусу.
      diaphragm_blade_1..9    лепестки, каждый вращается на своей оси.

    Лепестки твёрдые и не режут друг друга: каждый лежит в своей чуть наклонной плоскости (как лопасть)
    и вращается только в ней, поэтому у центра все девять идут по кругу один над другим.
*/
(
	local N = 9                    -- лепестков
	local openR = 33.0             -- радиус отверстия, открыто
	local closedR = 6.0            -- радиус отверстия, закрыто (меньше нельзя: лепестки встретятся у центра)
	local pinR = 51.0              -- радиус, на котором стоят оси
	local maxR = 55.0              -- лепесток не выходит за этот радиус
	local tipA = 98.0, tailA = 20.0, taperFrom = 0.24      -- длина лепестка вперёд и назад от оси, градусы; где он начинает сужаться
	local slope = 0.18, slopeA = 82.0                      -- наклон плоскости лепестка и его направление
	local thick = 0.22, rim = 0.8                          -- толщина лепестка; светлая полоска по краю
	local bendA = 12.0, tailW = 5.0                       -- откуда край хвоста уходит к кольцу; ширина хвоста на конце
	local steps = 16, segs = 32                            -- сегментов на лепесток и на кольцо (32 = как у торца sp_02)
	local keysAt = #(#(0, 0), #(60, 100), #(75, 100), #(135, 0), #(150, 0))      -- кадр, закрытие в %

	local turnK = (openR - closedR) / (2 * pinR)           -- поворот = 2 * asin(turnK * закрытие)
	local fullTurn = 2 * asin turnK

	fn addQuad fs ids tv a b c d id = (append fs [a, b, c]; append fs [a, c, d]; append ids id; append ids id)

	fn build nm vs fs ids tv lay = (
		local m = mesh name:nm vertices:vs faces:fs materialIDs:ids
		meshop.setNumMaps m 2; meshop.setMapSupport m 1 true
		meshop.setNumMapVerts m 1 tv.count; meshop.setNumMapFaces m 1 fs.count
		for i = 1 to tv.count do meshop.setMapVert m 1 i tv[i]
		for i = 1 to fs.count do meshop.setMapFace m 1 i fs[i]
		-- the diagonal of every quad is hidden, so Editable Poly gets quads
		for i = 1 to fs.count - 1 by 2 do if fs[i].x == fs[i + 1].x and fs[i].z == fs[i + 1].y do (setEdgeVis m i 3 false; setEdgeVis m (i + 1) 1 false)
		meshop.autoSmooth m #all 32
		update m
		convertToPoly m
		lay.addNode m
		m
	)

	-- how far out the blade may reach at the angle a: inside the housing both open and closed
	fn outerR a = (
		local r
		if a >= 0 then (
			local u = a / tipA
			r = if u < taperFrom then maxR else openR + 0.9 + (maxR - openR - 0.9) * sqrt (amax 0.0 (1 - ((u - taperFrom) / (1 - taperFrom)) ^ 2))
		) else (
			r = maxR
			local x, y, go = true
			while go and r > openR + 2 do (
				x = r * cos a - pinR; y = r * sin a
				go = length [x * cos fullTurn - y * sin fullTurn + pinR, x * sin fullTurn + y * cos fullTurn] > maxR
				if go do r -= 0.05
			)
		)
		r
	)

	local old = for o in objects where matchPattern o.name pattern:"diaphragm_*" and o.layer.name == "diaphragm" collect o
	delete old
	local lay = LayerManager.getLayerFromName "diaphragm"
	if lay == undefined do lay = LayerManager.newLayerFromName "diaphragm"

	-- materials
	fn metal nm c r m = (local p = PhysicalMaterial name:nm; p.base_color = c; p.roughness = r; p.metalness = m; p)
	local mat = MultiMaterial numsubs:3 name:"diaphragm_mat"
	mat.materialList[1] = metal "diaphragm_blade" (color 20 21 23) 0.42 0.7
	mat.materialList[2] = metal "diaphragm_blade_edge" (color 150 152 156) 0.3 0.7
	mat.materialList[3] = metal "diaphragm_ring" (color 118 120 124) 0.35 0.8

	-- control
	local ctrl = Circle name:"diaphragm_CTRL" radius:64 wirecolor:yellow
	lay.addNode ctrl
	local ca = attributes diaphragmAttr
	(
		parameters main rollout:roll (closing type:#float ui:spClose default:0 animatable:true)
		rollout roll "Диафрагма" (spinner spClose "Закрытие, %" range:[0, 100, 0] type:#float)
	)
	custAttributes.add ctrl.baseObject ca

	-- housing: a C-shaped profile turned around the axis
	local prof = #([57.6, 3.6], [58.6, 2.6], [58.6, -11.0], [57.4, -12.2], [50, -12.2], [45, -10.9], [45, -10.3], [55.6, -10.3], [55.6, 2.4], [45, 2.4], [45, 3.0], [46, 3.6])      -- the front is at -Z
	local np = prof.count, vs = #(), fs = #(), ids = #(), tv = #(), i, j
	for i = 0 to segs - 1 do for p in prof do (
		append vs [p.x * cos (360.0 * i / segs), p.x * sin (360.0 * i / segs), p.y]; append tv [0.5 + vs[vs.count].x / 130, 0.5 + vs[vs.count].y / 130, 0])
	for i = 0 to segs - 1 do for j = 1 to np do (
		local a = i * np, b = (mod (i + 1) segs) as integer * np, k = (mod j np) as integer + 1
		addQuad fs ids tv (a + j) (a + k) (b + k) (b + j) 3
	)
	local ring = build "diaphragm_ring" vs fs ids tv lay
	ring.material = mat; ring.parent = ctrl

	-- one blade, in the plane of its own: origin on the pin, the light strip looks to the front (-Z)
	vs = #(); fs = #(); ids = #(); tv = #()
	local nr = steps + 1
	for i = 0 to steps do (
		local a = -tailA + (tipA + tailA) * i / steps, ro = outerR a, ri = openR
		if a < bendA do (local u = (bendA - a) / (tailA + bendA); ri += (outerR -tailA - openR - rim - tailW) * u ^ 2)      -- the tail turns to the ring, so the light line runs up to it
		for q in #(#(ri, -1), #(ri + rim, -1), #(ro, -1), #(ri, 1), #(ro, 1)) do (
			append vs [q[1] * cos a - pinR, q[1] * sin a, q[2] * thick / 2]
			append tv [0.5 + q[1] * cos a / 130, 0.5 + q[1] * sin a / 130, 0]
		)
	)
	for i = 0 to steps - 1 do (
		local a = i * 5, b = a + 5
		addQuad fs ids tv (a + 1) (b + 1) (b + 2) (a + 2) 2
		addQuad fs ids tv (a + 2) (b + 2) (b + 3) (a + 3) 1
		addQuad fs ids tv (a + 4) (a + 5) (b + 5) (b + 4) 1
		addQuad fs ids tv (a + 1) (a + 4) (b + 4) (b + 1) 2
		addQuad fs ids tv (a + 3) (b + 3) (b + 5) (a + 5) 1
	)
	local e = steps * 5
	addQuad fs ids tv 2 3 5 4 1; append fs [1, 2, 4]; append ids 1
	addQuad fs ids tv (e + 2) (e + 4) (e + 5) (e + 3) 1; append fs [e + 1, e + 4, e + 2]; append ids 1

	-- the plane of the blade number 1: the pin stands square to it
	local nrm = normalize [slope * sin slopeA, -slope * cos slopeA, 1]
	local ax = normalize (cross [0, 0, 1] nrm)
	local tilt = (angleaxis (acos nrm.z) ax) as matrix3
	if distance ([0, 0, 1] * tilt) nrm > 0.01 do tilt = (angleaxis (-acos nrm.z) ax) as matrix3
	tilt.row4 = [pinR, 0, -slope * pinR * sin slopeA]

	for i = 1 to N do (
		local tm = tilt * (rotateZMatrix (360.0 * (i - 1) / N))
		local pv = #(), pf = #(), pid = #(), pt = #(), s = 8
		for z in #(-1.5, -thick / 2 - 0.02) do for j = 0 to s - 1 do (append pv [1.3 * cos (360.0 * j / s), 1.3 * sin (360.0 * j / s), z]; append pt [0.5 + 0.01 * cos (360.0 * j / s), 0.5 + 0.01 * sin (360.0 * j / s), 0])
		for j = 1 to s do (local k = (mod j s) as integer + 1; addQuad pf pid pt j k (s + k) (s + j) 3)
		for j = 2 to s - 1 do (append pf [s + 1, s + j, s + j + 1]; append pid 3; append pf [1, j + 1, j]; append pid 3)
		local pin = build ("diaphragm_pin_" + i as string) pv pf pid pt lay
		pin.transform = tm; pin.material = mat; pin.parent = ring

		local blade = build ("diaphragm_blade_" + i as string) vs fs ids tv lay
		blade.transform = tm; blade.material = mat; blade.parent = pin
		blade.rotation.controller = Euler_XYZ()
		local ex = Float_Expression()
		ex.AddScalarTarget "c" ctrl.baseObject.diaphragmAttr[#closing]
		ex.SetExpression ("degToRad(2 * asin(" + (turnK / 100) as string + " * c))")
		blade.rotation.controller[3].controller = ex
		setTransformLockFlags pin #all; setTransformLockFlags blade #all      -- move, turn and scale diaphragm_CTRL only: scaling a blade by hand breaks its angles
	)

	-- a loop: closes, waits, opens, waits
	ctrl.baseObject.diaphragmAttr[#closing].controller = Bezier_Float()
	local cc = ctrl.baseObject.diaphragmAttr[#closing].controller
	for k in keysAt do (local key = addNewKey cc k[1]; key.value = k[2]; key.inTangentType = #flat; key.outTangentType = #flat)
	setBeforeORT cc #cycle; setAfterORT cc #cycle

	ctrl.transform = rotateXMatrix -90            -- faces the Front view
	"готово"
)
