-- AuroraCap.ms
-- Northern-lights cap (auroral oval) around the north pole (+Z) of a planet sphere.
-- Builds vertical curtain bands (Editable Mesh) with an additive self-illuminated Standard material:
--   bright green-white lower edge -> green -> faint magenta top, vertical ray streaks (animated noise).
-- Works with Scanline. Re-running replaces the old aurora objects (names start with "Aurora_").
-- Settings below: planet radius / centre, oval colatitude, curtain heights.

(
    local planet   = $Surface                 -- planet sphere (centre = pivot)
    local R        = 50.0                     -- planet radius (scene units)
    local C        = if planet != undefined then planet.pos else [0,0,0]
    local nightDir = [0,1,0]                  -- night side direction (away from the sun light)
    local segs     = 900                      -- segments around the oval
    local rowsC    = 14                       -- curtain rows from the lower edge to the top
    local frames   = 300                      -- animation length (noise drift)

    -- one band: colatitude th0 (deg), bottom height h0, curtain height hh (scene units), seed, brightness, glow?
    -- (1 unit ~ 127 km for R = 50; glow band: hh = width across the oval in degrees)
    local bands = #(
        #(19.0, 0.80, 2.60, 1.3, 1.00, false),
        #(20.6, 0.85, 1.80, 4.7, 0.65, false),
        #(17.6, 0.95, 3.20, 8.1, 0.40, false),
        #(19.2, 0.70, 7.00, 1.3, 0.25, true)
    )

    fn smoothstep a b x = ( local t = amin 1.0 (amax 0.0 ((x - a) / (b - a))); t*t*(3.0 - 2.0*t) )
    fn lerpC a b t = a + (b - a) * t

    for o in (objects as array) where matchPattern o.name pattern:"Aurora_*" do delete o

    -- ---------- material ----------
    local streak = Noise name:"Aurora_Rays"
    streak.type = 1                           -- fractal
    streak.size = 1.0
    streak.levels = 4
    streak.thresholdLow = 0.15
    streak.thresholdHigh = 0.8
    streak.coords.coordType = 2               -- explicit map channel
    streak.coords.mapChannel = 1
    streak.coords.Tiling = [1, 1, 1]
    streak.coords.blur = 0.3
    streak.color1 = color 25 25 25
    streak.color2 = color 255 255 255

    local vcol = Vertex_Color name:"Aurora_Color"        -- channel 0: colour x brightness
    vcol.map = 0
    local vint = Vertex_Color name:"Aurora_Intensity"    -- channel 2: grey opacity
    vint.map = 2

    local illum = RGB_Multiply name:"Aurora_Illum"
    illum.map1 = vcol
    illum.map2 = streak
    local opac = RGB_Multiply name:"Aurora_Opacity"
    opac.map1 = vint
    opac.map2 = streak

    local mat = StandardMaterial name:"Aurora_MTL"
    mat.diffuse = black
    mat.ambient = black
    mat.specularLevel = 0
    mat.glossiness = 0
    mat.twoSided = true
    mat.opacityType = 2                       -- additive
    mat.useSelfIllumColor = true
    mat.selfIllumMap = illum
    mat.selfIllumMapEnable = true
    mat.selfIllumMapAmount = 100
    mat.opacityMap = opac
    mat.opacityMapEnable = true
    mat.opacityMapAmount = 100

    -- soft glow of the oval (no rays)
    local glowMat = StandardMaterial name:"Aurora_Glow_MTL"
    glowMat.diffuse = black
    glowMat.ambient = black
    glowMat.specularLevel = 0
    glowMat.glossiness = 0
    glowMat.twoSided = true
    glowMat.opacityType = 2
    glowMat.useSelfIllumColor = true
    glowMat.selfIllumMap = Vertex_Color name:"Aurora_Glow_Color" map:0
    glowMat.selfIllumMapEnable = true
    glowMat.opacityMap = Vertex_Color name:"Aurora_Glow_Intensity" map:2
    glowMat.opacityMapEnable = true

    -- animated drift of the rays
    with animate on
    (
        at time 0 streak.phase = 0.0
        at time frames streak.phase = 4.0
    )

    -- ---------- geometry ----------
    local made = #()
    for bi = 1 to bands.count do
    (
        local b = bands[bi]
        local th0 = b[1], h0 = b[2], hh = b[3], sd = b[4], gain = b[5], isGlow = b[6]
        local rows = if isGlow then 9 else rowsC
        local verts = #(), uvs = #(), cols = #(), ints = #(), faces = #()
        for i = 0 to segs do
        (
            local u = i as float / segs
            local a = u * 360.0
            -- S-folds of the curtain: shift along the oval, plus wavy colatitude
            local aF = if isGlow then a else a + 0.45 * sin (a*24.0 + sd*57.0) + 0.15 * sin (a*61.0 + sd*13.0)
            local th = th0 + 2.4 * sin (a*2.0 + 40.0) + 1.1 * sin (a*5.0 + 90.0) \
                           + (if isGlow then 0.0 else 0.35 * sin (a*11.0 + sd*25.0) + 0.12 * sin (a*23.0 + sd*70.0))
            local dirV = [sin th * cos aF, sin th * sin aF, cos th]

            -- brightness along the oval: patches + brighter on the night side
            local patch = 0.5 + 0.30 * sin (a*3.0 + sd*33.0) + 0.25 * sin (a*7.0 + sd*11.0) + 0.15 * sin (a*17.0 + sd*5.0)
            patch = amax 0.15 (amin 1.0 patch)
            local night = 0.5 + 0.5 * (dot (normalize [dirV.x, dirV.y, 0]) nightDir)
            local bright = gain * patch * (0.35 + 0.65 * night)

            for j = 0 to rows - 1 do
            (
                local v = j as float / (rows - 1)
                local cGreenW = [0.45, 1.0, 0.55]
                local cGreen  = [0.05, 0.9, 0.25]
                local cMag    = [0.9, 0.2, 0.7]
                local col, f
                if isGlow then
                (
                    -- flat diffuse ribbon at the lower-edge altitude, across the oval (hh = width in degrees)
                    local thv = th + (v - 0.5) * hh
                    local dv = [sin thv * cos aF, sin thv * sin aF, cos thv]
                    append verts (C + dv * (R + h0))
                    append uvs [u, v, 0]
                    local q = (v - 0.5) / 0.2
                    f = exp (-(q * q))      -- (no ^ here: a negative float base gives NaN)
                    col = cGreen
                )
                else
                (
                    local hv = h0 + hh * v
                    append verts (C + dirV * (R + hv))
                    append uvs [u * 70.0, v * 0.6, 0]            -- many rays along the oval, long in height
                    -- vertical profile: sharp lower edge, long fading top
                    f = (smoothstep 0.0 0.06 v) * (exp (-2.2 * v)) * (1.0 - smoothstep 0.85 1.0 v)
                    col = if v < 0.3 then lerpC cGreenW cGreen (smoothstep 0.0 0.3 v) \
                                     else lerpC cGreen cMag (smoothstep 0.45 0.95 v)
                )
                local k = amin 1.0 (bright * f * 2.0)
                append cols (col * k)
                append ints [k, k, k]
            )
        )
        for i = 0 to segs - 1 do
            for j = 0 to rows - 2 do
            (
                local p00 = i*rows + j + 1
                local p01 = p00 + 1
                local p10 = (i+1)*rows + j + 1
                local p11 = p10 + 1
                append faces [p00, p10, p11]
                append faces [p00, p11, p01]
            )

        local m = mesh vertices:verts faces:faces name:(if isGlow then "Aurora_Glow" else "Aurora_Band" + bi as string)
        meshop.setNumMaps m 3 keep:true
        for ch in #(0, 1, 2) do
        (
            meshop.setMapSupport m ch true
            meshop.setNumMapVerts m ch verts.count
            meshop.setNumMapFaces m ch faces.count
        )
        for k = 1 to verts.count do
        (
            meshop.setMapVert m 0 k cols[k]
            meshop.setMapVert m 1 k uvs[k]
            meshop.setMapVert m 2 k ints[k]
        )
        for k = 1 to faces.count do
            for ch in #(0, 1, 2) do meshop.setMapFace m ch k faces[k]
        for k = 1 to faces.count do setFaceSmoothGroup m k 1
        update m

        m.material = if isGlow then glowMat else mat
        m.castShadows = false
        m.receiveshadows = false
        m.applyAtmospherics = false
        m.wirecolor = color 60 255 120
        append made m
    )

    if planet != undefined then for m in made do m.parent = planet
    format "Aurora: % bands, % faces each\n" made.count (getNumFaces made[1])
    made.count
)
