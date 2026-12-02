/*  bot8_crab_rig.ms
    Auto-rig + animation for bot#8 (VR_Shooter NPC): 4 legs (axis -> upper -> mid -> foot),
    8 petal sashes (lower + upper), turret (axis_5 + gun).

    What it does
    1. Cleans node transforms: scale 1, no object offset, no mirrors. World geometry stays in place.
       Pivots get clean frames (Z up, X radial / hinge), mirrored meshes get flipped faces.
    2. Hierarchy: bot8_root > body > axis_N > leg upper > leg mid > leg foot,
                  body > sash lower > sash upper, body > axis_5 > gun,
                  bot8_root > IK_foot_N (foot targets).
    3. Legs: analytic 2-bone IK in script controllers. axis_1..4 rotate ONLY around the vertical (Z) axis.
       Foot keeps its world tilt. Animate IK_foot_N helpers.
    4. Petals: custom attribute "bloom" (0..100) on bot8_root drives all sashes (hinge rotation only).
    5. Animation: seamless loop 0..239 - crab walk in place 0..60 (trot, 10-frame cycle, stride 60),
       stop 60..80, petals open 80..110, hold, close 130..160, start 160..180, walk 180..240.
       IN_PLACE=false adds root motion.

    Run: fileIn this file in the opened bot#8.max. Run once (it checks for bot8_root).
*/

(
    if isValidNode (getNodeByName "bot8_root") then (
        format "bot8 rig already exists (bot8_root): rig step skipped, animation is rebuilt\n"
    ) else (

    local N = getNodeByName
    local eZ = [0,0,1]

    fn radialFrame er p = (
        er = normalize [er.x, er.y, 0]
        local et = cross eZ er
        matrix3 er et eZ p
    )

    -- move node pivot/frame to newTM, keep world-space vertices, reset object offset and scale
    fn bakeNode obj newTM = (
        local otm = obj.objecttransform
        local det = dot (cross otm.row1 otm.row2) otm.row3
        local bo = obj.baseobject
        local nv = polyop.getNumVerts bo
        local w = for i = 1 to nv collect ((polyop.getVert bo i) * otm)
        obj.objectoffsetpos = [0,0,0]
        obj.objectoffsetrot = quat 0 0 0 1
        obj.objectoffsetscale = [1,1,1]
        obj.transform = newTM
        local inv = inverse newTM
        for i = 1 to nv do polyop.setVert bo i (w[i] * inv)
        -- mirrored source transforms leave faces inside-out: check signed volume, flip if negative
        -- (polyop.flipNormals does nothing here, so Normal modifier + collapse)
        local m = snapshotAsMesh obj
        local vol = 0.0
        for f = 1 to m.numfaces do (
            local fc = getFace m f
            vol += dot (getVert m fc.x) (cross (getVert m fc.y) (getVert m fc.z))
        )
        delete m
        if vol < 0 do (
            addModifier obj (Normalmodifier flip:true)
            maxOps.CollapseNodeTo obj 1 true
        )
        det
    )

    fn wverts obj = (
        local bo = obj.baseobject
        for i = 1 to (polyop.getNumVerts bo) collect ((polyop.getVert bo i) * obj.objecttransform)
    )

    -- hinge at bottom outer edge of a petal, er = radial direction
    fn petalHinge obj er = (
        local vs = wverts obj
        local zmin = 1e9
        for v in vs do if v.z < zmin do zmin = v.z
        local rmax = -1e9
        for v in vs where v.z < zmin + 1.0 do (local r = dot v er; if r > rmax do rmax = r)
        (er * rmax) + [0,0,zmin]
    )

    -- foot contact point (average of lowest vertices)
    fn footToe obj = (
        local vs = wverts obj
        local zmin = 1e9
        for v in vs do if v.z < zmin do zmin = v.z
        local acc = [0,0,0]; local c = 0
        for v in vs where v.z < zmin + 0.5 do (acc += v; c += 1)
        acc / c
    )

    fn pl v S er = [dot (v - S) er, (v - S).z, 0]

    local legs = #(
        #("axis_1", "leg_1",  "leg_2",  "leg_3"),
        #("axis_2", "leg_4",  "leg_5",  "leg_6"),
        #("axis_3", "leg_7",  "leg_8",  "leg_9"),
        #("axis_4", "leg_10", "leg_11", "leg_12")
    )
    local sashes = #(
        #("sash_1", "sash_2", [1,0,0]),
        #("sash_3", "sash_4", [0,-1,0]),
        #("sash_5", "sash_6", [-1,0,0]),
        #("sash_7", "sash_8", [0,1,0])
    )

    undo "bot8 auto-rig" on (
    with animate off (
    sliderTime = 0f

    ---------------------------------------------------------------- 1. clean transforms
    local body = N "body"
    local bodyP = body.pivot
    bakeNode body (transMatrix bodyP)
    bakeNode (N "axis_5") (transMatrix (N "axis_5").pivot)
    bakeNode (N "gun") (transMatrix (N "gun").pivot)

    local legData = #()
    for L in legs do (
        local ax = N L[1]; local up = N L[2]; local md = N L[3]; local ft = N L[4]
        local S  = up.pivot; local K = md.pivot; local A = ft.pivot
        local er = normalize [K.x - S.x, K.y - S.y, 0]
        local toe = footToe ft
        bakeNode ax (transMatrix ax.pivot)
        bakeNode up (radialFrame er S)
        bakeNode md (radialFrame er K)
        bakeNode ft (radialFrame er A)
        append legData #(ax, up, md, ft, S, K, A, toe, er)
    )

    local sashData = #()
    for P in sashes do (
        local lo = N P[1]; local hi = N P[2]; local er = P[3]
        local hL = petalHinge lo er
        local hH = petalHinge hi er
        local et = cross eZ er
        -- X = hinge axis (tangent), Z up
        bakeNode lo (matrix3 et (cross eZ et) eZ hL)
        bakeNode hi (matrix3 et (cross eZ et) eZ hH)
        append sashData #(lo, hi, er)
    )

    ---------------------------------------------------------------- 2. helpers + hierarchy
    local root = Point name:"bot8_root" pos:[0,0,0] size:180 box:false cross:true axistripod:false centermarker:false wirecolor:(color 255 200 0)
    body.parent = root
    (N "axis_5").parent = body
    (N "gun").parent = (N "axis_5")

    for d in legData do (
        d[1].parent = body
        d[2].parent = d[1]
        d[3].parent = d[2]
        d[4].parent = d[3]
    )
    for d in sashData do (
        d[1].parent = body
        d[2].parent = d[1]
    )

    -- bloom attribute on root
    local ca = attributes bot8Ctrl (
        parameters main rollout:ro (
            bloom type:#float ui:spBloom default:0
        )
        rollout ro "bot8 controls" (
            spinner spBloom "Bloom %" range:[0,100,0]
        )
    )
    custAttributes.add root ca
    root.baseobject.bot8Ctrl.bloom.controller = bezier_float()

    ---------------------------------------------------------------- 3. legs: IK targets + script controllers
    local bodyInv = inverse body.transform
    local feet = #()
    for i = 1 to legData.count do (
        local d = legData[i]
        local S = d[5]; local K = d[6]; local A = d[7]; local toe = d[8]; local er = d[9]
        local ft = Point name:("IK_foot_" + i as string) pos:toe size:25 box:true cross:false wirecolor:(color 0 220 255)
        ft.parent = root
        append feet ft

        -- rest plane data (radial r, height z) relative to shoulder S
        local k0 = pl K S er; local a0 = pl A S er; local t0 = pl toe S er
        local L1 = length k0
        local L2 = length (a0 - k0)
        local A10 = atan2 k0.y k0.x
        local A20 = atan2 (a0.y - k0.y) (a0.x - k0.x)
        local TR = t0.x - a0.x      -- toe offset from ankle (radial)
        local TZ = t0.y - a0.y      -- toe offset from ankle (height)
        local Sb = S * bodyInv      -- shoulder in body space
        local psi0 = atan2 er.y er.x

        local head = "local t = tgt.pos * inverse bdy.transform\n" + \
            "local dx = t.x - (" + Sb.x as string + "); local dy = t.y - (" + Sb.y as string + ")\n"
        local ik = head + \
            "local r = (sqrt (dx*dx + dy*dy)) - (" + TR as string + ")\n" + \
            "local z = t.z - (" + Sb.z as string + ") - (" + TZ as string + ")\n" + \
            "local L1 = " + L1 as string + "; local L2 = " + L2 as string + "\n" + \
            "local d0 = sqrt (r*r + z*z); local d = amax ((abs (L1 - L2)) + 0.01) (amin d0 (L1 + L2 - 0.01))\n" + \
            "if d0 > 0.0001 do (r = r * d / d0; z = z * d / d0)\n" + \
            "local ca = (L1*L1 + d*d - L2*L2) / (2.0*L1*d); ca = amax -1.0 (amin 1.0 ca)\n" + \
            "local a1 = (atan2 z r) + (acos ca)\n" + \
            "local a2 = atan2 (z - L1*(sin a1)) (r - L1*(cos a1))\n" + \
            "local u1 = a1 - (" + A10 as string + "); local u2 = a2 - (" + A20 as string + ")\n"

        -- axis: Euler, only Z driven (vertical axis), X/Y fixed at 0
        local axC = Euler_XYZ()
        d[1].rotation.controller = axC
        local zs = Float_Script()
        zs.addNode "tgt" ft
        zs.addNode "bdy" body
        zs.script = head + "local a = (atan2 dy dx) - (" + psi0 as string + ")\n" + \
            "if a > 180 do a -= 360\nif a < -180 do a += 360\ndegToRad a"
        d[1].rotation.controller.Z_Rotation.controller = zs

        -- upper / mid / foot: rotation about local Y (tangent hinge)
        local outs = #("degToRad (-u1)", "degToRad (-(u2 - u1))", "degToRad (u2)")
        for j = 1 to 3 do (
            local nd = d[j + 1]
            -- rest relative rotation is a pure yaw (frames share Z up); Euler sub-values are in degrees
            local rel = nd.transform * inverse nd.parent.transform
            local yaw = atan2 rel.row1.y rel.row1.x
            local c = Euler_XYZ()
            nd.rotation.controller = c
            c.X_Rotation.controller.value = 0.0
            c.Z_Rotation.controller.value = yaw
            local ys = Float_Script()
            ys.addNode "tgt" ft
            ys.addNode "bdy" body
            ys.script = ik + outs[j]
            c.Y_Rotation.controller = ys
        )
    )

    ---------------------------------------------------------------- 4. petals driven by bloom
    for d in sashData do (
        for j = 1 to 2 do (
            local nd = d[j]
            local rel = nd.transform * inverse nd.parent.transform
            local yaw = atan2 rel.row1.y rel.row1.x
            local c = Euler_XYZ()
            nd.rotation.controller = c
            c.Y_Rotation.controller.value = 0.0
            c.Z_Rotation.controller.value = yaw
            local xs = Float_Script()
            xs.addTarget "b" root.baseobject.bot8Ctrl.bloom.controller
            if j == 1 then
                xs.script = "local k = amin 1.0 (b / 70.0)\nk = k*k*(3 - 2*k)\ndegToRad (80.0 * k)"
            else
                xs.script = "local k = amax 0.0 ((b - 30.0) / 70.0)\nk = k*k*(3 - 2*k)\ndegToRad (35.0 * k)"
            c.X_Rotation.controller = xs
        )
    )

    ---------------------------------------------------------------- 5. locks
    for d in legData do (
        setTransformLockFlags d[1] #{1,2,3,4,5,7,8,9}
        for j = 2 to 4 do setTransformLockFlags d[j] #{1,2,3,4,6,7,8,9}
    )
    for d in sashData do (
        setTransformLockFlags d[1] #{1,2,3,5,6,7,8,9}
        setTransformLockFlags d[2] #{1,2,3,5,6,7,8,9}
    )

    -- selection set for animators
    selectionSets["bot8_controls"] = #(root, body) + feet
    for f in feet do f.rotation.controller = Euler_XYZ()

    global bot8_rig_feet = feet
    global bot8_rig_root = root
    global bot8_rig_body = body
    ) -- animate off
    ) -- undo
    format "bot8 rig built\n"
    )
)

/* ------------------------------------------------------------------ 6. animation (re-runnable)
   One seamless loop of 240 frames (frame 240 = frame 0; playback range 0..239):
     0..60    crab walk in place, 6 cycles x 10 frames, trot (IK_foot_1+3 / IK_foot_2+4), body crouched
     60..80   stop: feet step to neutral, body rises
     80..110  petals open (bloom 0 -> 100), hold 110..130, close 130..160
     160..180 start: body crouches, feet step back into the gait
     180..240 crab walk in place, 6 cycles
   IN_PLACE=false adds root motion on bot8_root X during walk segments.
   Rest pose (body + IK_foot_N) is stored once in user props "bot8_rest" and reused on re-runs.
*/
(
    local root = getNodeByName "bot8_root"
    local body = getNodeByName "body"
    local feet = for i = 1 to 4 collect getNodeByName ("IK_foot_" + i as string)
    local pairA = #{1,3}

    local STRIDE = 60.0      -- foot travel relative to root during one stance (was 48)
    local INWARD = 14.0      -- feet pulled toward body while walking, keeps the long stride in reach
    local LIFT   = 24.0      -- foot lift during swing
    local CROUCH = -15.0     -- body height while walking
    local BOB    = 1.5
    local CYCLE  = 10        -- frames per gait cycle (was 20: 2x faster)
    local IN_PLACE = true    -- false: root motion along X
    local LOOP   = 240
    local W1 = 60            -- end of first walk
    local OPEN0 = 80; local OPEN1 = 110; local CLOSE0 = 130; local CLOSE1 = 160
    local W2 = 180           -- start of second walk

    fn smoothK s = s*s*(3.0 - 2.0*s)
    fn clamp01 s = amax 0.0 (amin 1.0 s)
    -- foot offset along X for a phase 0..CYCLE (swing first half, stance second half)
    fn footOff ph stride lift cyc = (
        local half = cyc / 2.0
        if ph < half then (
            local s = ph / half
            [-stride/2.0 + stride * (smoothK s), 0, lift * (sin (180.0 * s))]
        ) else (
            local u = (ph - half) / half
            [stride/2.0 - stride * u, 0, 0]
        )
    )
    fn clearPos n = (
        n.position.controller = Position_XYZ()
        deleteKeys n.position.controller #allKeys   -- new controller copies old keys
        -- loop ORT from a previous run would wrap new keys back into the old cycle: reset it
        local pc = n.position.controller
        for sub in #(pc.X_Position.controller, pc.Y_Position.controller, pc.Z_Position.controller) do (setBeforeORT sub #constant; setAfterORT sub #constant)
    )
    fn subs ctrl = #(ctrl.X_Position.controller, ctrl.Y_Position.controller, ctrl.Z_Position.controller)
    fn linKeys ctrl = (
        for sub in (subs ctrl) do (
            for k in sub.keys do (k.inTangentType = #linear; k.outTangentType = #linear)
            setBeforeORT sub #loop; setAfterORT sub #loop
        )
    )
    fn restOf n = (
        local p = getUserProp n "bot8_rest"
        if p == undefined then (
            p = at time 230 (in coordsys parent n.pos)   -- rest frame of the previous layout / fresh rig
            setUserProp n "bot8_rest" p
            p
        ) else execute p
    )
    -- after section 8 every pivot is Y-up: the math below stays Z-up, P converts to the parent's Y-up frame
    local yup = root.transform.row2.z > 0.9
    fn toYup p = [p.x, p.z, -p.y]
    fn fromYup p = [p.x, -p.z, p.y]
    fn P p = if (getNodeByName "bot8_root").transform.row2.z > 0.9 then [p.x, p.z, -p.y] else p

    local bloomC = root.baseobject.bot8Ctrl.bloom.controller   -- keep: petal scripts target it
    deleteKeys bloomC #allKeys
    setBeforeORT bloomC #constant; setAfterORT bloomC #constant   -- see clearPos
    root.bloom = 0
    local bodyRest = restOf body
    local neutral = for f in feet collect (restOf f)
    if yup do (bodyRest = fromYup bodyRest; neutral = for n in neutral collect (fromYup n))
    clearPos root; clearPos body
    for f in feet do clearPos f
    root.pos = [0,0,0]

    animationRange = interval 0 (LOOP - 1)
    sliderTime = 0f

    -- inward offset for foot i (toward body center, in the XY plane)
    local inw = for n in neutral collect (-INWARD * (normalize [n.x, n.y, 0]))

    fn walkPose t body bodyRest feet neutral inw pairA stride lift crouch bob cyc = (
        in coordsys parent body.pos = P (bodyRest + [0, 1.5 * (sin (360.0 * t / cyc)), crouch + bob * (cos (360.0 * t / (cyc / 2.0)))])
        for i = 1 to 4 do (
            local ph = if pairA[i] then (mod t cyc) else (mod (t + cyc / 2) cyc)
            in coordsys parent feet[i].pos = P (neutral[i] + inw[i] + (footOff ph stride lift cyc))
        )
    )

    undo "bot8 animation" on (
    with animate on (
        -- walk 1 and walk 2 (phase continues: 0, 60, 180, 240 are all cycle starts)
        for t = 0 to W1 do at time t walkPose t body bodyRest feet neutral inw pairA STRIDE LIFT CROUCH BOB CYCLE
        for t = W2 to LOOP do at time t walkPose t body bodyRest feet neutral inw pairA STRIDE LIFT CROUCH BOB CYCLE

        -- stop 60..80: pair A swings -S/2 -> 0 (60..70), pair B +S/2 -> 0 (70..80), body rises after B lifts
        for t = W1 + 1 to W1 + 20 do at time t (
            local k = clamp01 ((t - W1 - 9) / 11.0)
            in coordsys parent body.pos = P (bodyRest + [0, 0, (CROUCH + BOB) * (1.0 - (smoothK k))])
            for i = 1 to 4 do (
                local s = clamp01 (if pairA[i] then ((t - W1) / 10.0) else ((t - W1 - 10) / 10.0))
                local x0 = if pairA[i] then (-STRIDE / 2.0) else (STRIDE / 2.0)
                local e = 1.0 - (smoothK s)
                in coordsys parent feet[i].pos = P (neutral[i] + inw[i] * e + [x0 * e, 0, 0.8 * LIFT * (sin (180.0 * s))])
            )
        )
        -- stand during bloom
        for t in #(OPEN0, CLOSE1) do at time t (
            in coordsys parent body.pos = P bodyRest
            for i = 1 to 4 do in coordsys parent feet[i].pos = P neutral[i]
        )
        -- start 160..180: body crouches; pair A slides 0 -> -S/2 (170..180, stance),
        -- pair B swings 0 -> +S/2 (170..180), lands at 180 where its stance begins
        for t = CLOSE1 + 1 to W2 - 1 do at time t (
            local k = clamp01 ((t - CLOSE1) / 11.0)
            in coordsys parent body.pos = P (bodyRest + [0, 0, (CROUCH + BOB) * (smoothK k)])
            local s = clamp01 ((t - CLOSE1 - 10) / 10.0)
            for i = 1 to 4 do (
                if pairA[i] then
                    in coordsys parent feet[i].pos = P (neutral[i] + inw[i] * s + [-STRIDE / 2.0 * s, 0, 0])
                else
                    in coordsys parent feet[i].pos = P (neutral[i] + inw[i] * (smoothK s) + [STRIDE / 2.0 * (smoothK s), 0, 0.8 * LIFT * (sin (180.0 * s))])
            )
        )

        -- root motion during walks only
        if not IN_PLACE do (
            local v = STRIDE / (CYCLE / 2.0)
            at time 0 root.pos = [0,0,0]
            at time W1 root.pos = [v * W1, 0, 0]
            at time W2 root.pos = [v * W1, 0, 0]
            at time LOOP root.pos = [v * (W1 + LOOP - W2), 0, 0]
        )

        -- petals
        at time 0      root.bloom = 0
        at time OPEN0  root.bloom = 0
        at time OPEN1  root.bloom = 100
        at time CLOSE0 root.bloom = 100
        at time CLOSE1 root.bloom = 0
        at time LOOP   root.bloom = 0
    )
    )
    linKeys body.position.controller
    for f in feet do linKeys f.position.controller
    if not IN_PLACE do for sub in (subs root.position.controller) do for k in sub.keys do (k.inTangentType = #linear; k.outTangentType = #linear)
    for k in bloomC.keys do (k.inTangentType = #flat; k.outTangentType = #flat)
    setBeforeORT bloomC #loop; setAfterORT bloomC #loop
    sliderTime = 0f
    format "bot8 animation built: loop 0-239 (walk 0-60, petals 80-160, walk 180-240)\n"
)

/* ------------------------------------------------------------------ 7. turret rig (re-runnable)
   axis_5 (turret base): rotates ONLY around the vertical axis (local Z = world up).
   gun: rotates ONLY around the horizontal X axis (trunnion axis; pivot sits at the trunnion center).
   Both: Euler XYZ, other rotation axes held at 0 and locked, position and scale locked.
*/
(
    local ax5 = getNodeByName "axis_5"
    local gun = getNodeByName "gun"
    undo "bot8 turret rig" on (
        for n in #(ax5, gun) do (
            if classof n.rotation.controller != Euler_XYZ do n.rotation.controller = Euler_XYZ()
        )
        local c = ax5.rotation.controller
        if ax5.transform.row2.z > 0.9 then (
            -- Y-up pivots (section 8): vertical axis is local Y
            c.X_Rotation.controller.value = 0.0
            c.Z_Rotation.controller.value = 0.0
            setTransformLockFlags ax5 #{1,2,3,4,6,7,8,9}    -- free: rotate Y (vertical)
        ) else (
            c.X_Rotation.controller.value = 0.0
            c.Y_Rotation.controller.value = 0.0
            setTransformLockFlags ax5 #{1,2,3,4,5,7,8,9}    -- free: rotate Z (vertical)
        )
        c = gun.rotation.controller
        c.Y_Rotation.controller.value = 0.0
        c.Z_Rotation.controller.value = 0.0
        setTransformLockFlags gun #{1,2,3,5,6,7,8,9}    -- free: rotate X
        local ss = selectionSets["bot8_controls"]
        local lst = if ss == undefined then #() else (for o in ss collect o)
        for n in #(ax5, gun) where findItem lst n == 0 do append lst n
        selectionSets["bot8_controls"] = lst
    )
    format "bot8 turret rig: axis_5 = Z only, gun = X only\n"
)

/* ------------------------------------------------------------------ 8. Y-up pivots (runs once)
   Turns the pivot of every rig node so local Y points up (local X kept, new Z = -old Y).
   Nothing moves in the world at any frame: mesh vertices are counter-rotated, and controllers are
   remapped for the new axes:
     position (parent space): X <- X, Y <- Z, Z <- -Y           (Position_XYZ tracks swapped / negated)
     rotation (Euler):        X <- X, Y <- Z, Z <- -Y, order XYZ -> XZY
   So: axis_1..4 and axis_5 turn around local Y (vertical), leg hinges are local Z,
   sashes and gun keep local X. IK scripts convert the target into the old Z-up body space.
   bot8_root gets +90 deg around X (its world position is kept).
*/
(
    local root = getNodeByName "bot8_root"
    if root.transform.row2.z > 0.9 then format "bot8: pivots already Y-up, skipped\n" else (

    fn collectH n arr = (append arr n; for c in n.children do collectH c arr; arr)
    local nodes = collectH root #()
    deleteItem nodes 1          -- root handled separately

    -- negate a float controller: script -> wrap, keyed -> negate keys, static -> negate value
    fn negCtrl c = (
        if classof c == Float_Script then
            c.script = "-(\n" + c.script + "\n)"
        else if c.keys.count == 0 then
            c.value = -c.value
        else
            for k in c.keys do k.value = -k.value
    )

    undo "bot8 Y-up pivots" on (
        sliderTime = 0f
        for n in nodes do (
            -- 1. geometry: object-space vertices to the new frame (x, z, -y)
            if classof n.baseobject == Editable_Poly do (
                local bo = n.baseobject
                for i = 1 to (polyop.getNumVerts bo) do (
                    local v = polyop.getVert bo i
                    polyop.setVert bo i [v.x, v.z, -v.y]
                )
            )
            -- 2. position tracks (values are in the parent's frame, the parent is converted too)
            local pc = n.position.controller
            local px = pc.X_Position.controller; local py = pc.Y_Position.controller; local pz = pc.Z_Position.controller
            pc.Y_Position.controller = pz
            pc.Z_Position.controller = py
            negCtrl py
            -- 3. rotation tracks; IK scripts read the target in body space -> convert back to Z-up
            local rc = n.rotation.controller
            local rx = rc.X_Rotation.controller; local ry = rc.Y_Rotation.controller; local rz = rc.Z_Rotation.controller
            for c in #(rx, ry, rz) where classof c == Float_Script and (findString c.script "inverse bdy.transform") != undefined do
                c.script = substituteString c.script "local t = tgt.pos * inverse bdy.transform" \
                    "local t = tgt.pos * inverse bdy.transform\nt = [t.x, -t.z, t.y]   -- body pivot is Y-up"
            rc.Y_Rotation.controller = rz
            rc.Z_Rotation.controller = ry
            negCtrl ry
            rc.axisOrder = 2            -- XZY: same composition as the old XYZ
        )
        -- 4. stored rest positions (parent space) for re-running the animation block
        for n in nodes do (
            local p = getUserProp n "bot8_rest"
            if p != undefined do (p = execute p; setUserProp n "bot8_rest" [p.x, p.z, -p.y])
        )
        -- 5. root: world position unchanged, local Y up
        root.rotation.controller.X_Rotation.controller.value = 90.0
        if root.transform.row2.z < 0.9 do root.rotation.controller.X_Rotation.controller.value = -90.0
        -- 6. locks follow the new axes
        for i = 1 to 4 do (
            setTransformLockFlags (getNodeByName ("axis_" + i as string)) #{1,2,3,4,6,7,8,9}   -- free Y
        )
        for n in #("leg_1","leg_2","leg_3","leg_4","leg_5","leg_6","leg_7","leg_8","leg_9","leg_10","leg_11","leg_12") do
            setTransformLockFlags (getNodeByName n) #{1,2,3,4,5,7,8,9}                         -- free Z (hinge)
        setTransformLockFlags (getNodeByName "axis_5") #{1,2,3,4,6,7,8,9}                      -- free Y
    )
    format "bot8: pivots turned to Y-up\n"
    )
)
