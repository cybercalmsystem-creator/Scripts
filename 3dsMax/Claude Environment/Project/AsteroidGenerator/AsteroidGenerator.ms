/*  Asteroid Generator for 3ds Max (MAXScript)
    -------------------------------------------
    Makes a field of unique rocky asteroids:
      - lumpy shape: a geosphere squashed/stretched on random axes, then displaced with layered
        fractal noise (big lumps + small bumps), plus impact craters (bowl + raised rim);
      - size spread like a real asteroid field: many small, few big (power law);
      - placed in a sphere field or a flat belt (ring) around a centre, without overlapping;
      - random rotation, faceted rocky smoothing, spherical UVs, one shared rock material
        (Physical Material with a noise bump), all on the "Asteroids" layer under one dummy.

    Use:  run the script (Scripting > Run Script...) - a window opens.
          Or from code:  AsteroidGen.generate count:40 minSize:10 maxSize:150 fieldType:#belt rseed:7 ...
    Clear removes everything the generator made (objects named "Asteroid_*" and the field dummy).
    Seed: the same seed and settings give the same field again.
*/

struct AsteroidGenStruct
(
    prefix = "Asteroid_",
    dummyName = "Asteroid_Field",
    layerName = "Asteroids",
    matName = "Asteroid_Rock",

    -- ---------- shape of one asteroid: an Editable Mesh node, radius about 1 ----------
    fn makeRock seg roughness craterCount seedOffset =
    (
        local m = GeoSphere radius:1.0 segs:seg baseType:2 smooth:false
        convertToMesh m
        local nv = getNumVerts m

        -- random stretch: few asteroids are round
        local sx = random 0.75 1.25, sy = random 0.6 1.0, sz = random 0.45 0.9

        -- craters: centre direction, angular radius, depth
        local cDir = #(), cRad = #(), cDep = #()
        for i = 1 to craterCount do
        (
            append cDir (normalize (random [-1,-1,-1] [1,1,1]))
            append cRad (random 0.14 0.45)
            append cDep (random 0.07 0.2)
        )

        for i = 1 to nv do
        (
            local p = normalize (getVert m i)
            -- layered noise: big lumps + medium + small bumps
            local q = p + seedOffset
            local n0 = noise3 (q * 0.7 + [7.1, 2.9, 31.5])           -- whole chunks: an irregular silhouette
            local n1 = noise3 (q * 1.6)
            local n2 = noise3 (q * 3.6 + [17.3, 5.1, 9.7])
            local n3 = noise3 (q * 8.5 + [3.3, 41.2, 13.9])
            local ridge = 1.0 - 2.0 * abs (noise3 (q * 2.4 + [11.0, 23.0, 5.0]))   -- sharp ridges and cracks
            local r = 1.0 + roughness * (0.6 * n0 + 0.55 * n1 + 0.3 * n2 + 0.16 * n3 + 0.12 * ridge)
            -- craters: bowl inside, raised rim around it
            for c = 1 to craterCount do
            (
                local ang = acos (amin 1.0 (amax -1.0 (dot p cDir[c])))
                local d = (degToRad ang) / cRad[c]          -- 0 at the centre, 1 at the rim
                if d < 1.6 do
                (
                    if d < 1.0 then r -= cDep[c] * (1.0 - d * d)
                    else r += cDep[c] * 0.45 * exp (-(((d - 1.0) / 0.2) ^ 2))
                )
            )
            setVert m i [p.x * r * sx, p.y * r * sy, p.z * r * sz]
        )
        update m
        m
    ),

    fn rockMaterial =
    (
        local mtl = undefined
        for x in sceneMaterials where x.name == matName do mtl = x
        if mtl != undefined do return mtl
        mtl = PhysicalMaterial name:matName
        mtl.base_color = color 92 86 80
        mtl.roughness = 0.88
        mtl.metalness = 0.0
        mtl.reflectivity = 0.35
        -- fine rocky grain in the colour and bump
        local grain = Noise name:"Asteroid_Grain" type:1 size:6.0 levels:6.0
        grain.color1 = color 70 65 60
        grain.color2 = color 125 118 108
        mtl.base_color_map = grain
        local bumpN = Noise name:"Asteroid_Bump" type:2 size:3.0 levels:5.0
        mtl.bump_map = bumpN
        mtl.bump_map_amt = 0.6
        mtl
    ),

    fn clearField =
    (
        local del = for o in objects where (matchPattern o.name pattern:(prefix + "*")) collect o
        if del.count > 0 do delete del
        del.count
    ),

    -- random point in the field
    fn fieldPoint fieldType centre radius beltWidth thickness =
    (
        if fieldType == #belt then
        (
            local a = random 0.0 360.0
            local rr = radius + random (-beltWidth * 0.5) (beltWidth * 0.5)
            centre + [rr * cos a, rr * sin a, random (-thickness * 0.5) (thickness * 0.5)]
        )
        else
        (
            -- uniform inside a sphere
            local v = [0, 0, 0]
            do v = random [-1,-1,-1] [1,1,1] while (length v) > 1.0
            centre + v * radius
        )
    ),

    fn generate count:30 minSize:10.0 maxSize:120.0 fieldType:#sphere centre:[0,0,0] radius:600.0 \
                beltWidth:300.0 thickness:80.0 detail:4 roughness:0.45 craters:7 rseed:1 clearOld:true =
    (
        if clearOld do clearField()
        seed rseed
        local mtl = rockMaterial()

        local lay = LayerManager.getLayerFromName layerName
        if lay == undefined do lay = LayerManager.newLayerFromName layerName

        local root = Dummy name:dummyName pos:centre boxsize:[20, 20, 20]
        lay.addNode root

        local placed = #(), placedR = #()
        local made = 0, skipped = 0
        local t0 = timeStamp()

        with undo off with redraw off
        (
            for i = 1 to count do
            (
                -- power law: many small, few big
                local k = (random 0.0 1.0) ^ 2.6
                local size = minSize + (maxSize - minSize) * k
                local rad = size * 0.5

                -- find a free spot (no overlaps)
                local pos = undefined
                for tries = 1 to 40 while pos == undefined do
                (
                    local p = fieldPoint fieldType centre radius beltWidth thickness
                    local free = true
                    for j = 1 to placed.count while free do
                        if (distance p placed[j]) < (rad + placedR[j]) * 1.15 do free = false
                    if free do pos = p
                )
                if pos == undefined then skipped += 1
                else
                (
                    -- small rocks need fewer polygons
                    -- geosphere segments: dense enough for craters on big rocks, light on small ones
                    local seg = if size < maxSize * 0.25 then amax 3 (detail + 2) else detail * 3
                    local obj = makeRock seg roughness (random (craters / 2) craters) (random [-50,-50,-50] [50,50,50])
                    obj.name = uniqueName prefix
                    obj.scale = [rad, rad, rad]
                    resetXForm obj
                    convertToMesh obj
                    meshop.autoSmooth obj #{1..obj.numfaces} 60.0     -- soft lumps, sharp only at real edges
                    addModifier obj (Uvwmap maptype:2)                -- spherical UVs
                    convertToMesh obj
                    obj.rotation = eulerAngles (random 0 360) (random 0 360) (random 0 360)
                    obj.pos = pos
                    obj.material = mtl
                    obj.wirecolor = color 110 100 90
                    obj.parent = root
                    lay.addNode obj
                    append placed pos
                    append placedR rad
                    made += 1
                )
            )
        )
        redrawViews()
        local polys = 0
        for o in objects where (matchPattern o.name pattern:(prefix + "*")) and (superClassOf o == GeometryClass) do polys += o.numfaces
        format "[AsteroidGen] % asteroids (% skipped, no room), % triangles, % s\n" made skipped polys ((timeStamp() - t0) / 1000.0)
        #(made, skipped, polys)
    )
)
global AsteroidGen = AsteroidGenStruct()

-- ---------------- window ----------------
try (destroyDialog AsteroidGenRollout) catch ()
rollout AsteroidGenRollout "Asteroid Generator" width:250
(
    group "Field"
    (
        radiobuttons rbType "Shape" labels:#("Sphere", "Belt") default:1 columns:2
        spinner spCount "Count" range:[1, 2000, 30] type:#integer
        spinner spRadius "Radius" range:[1, 1e6, 600] type:#worldunits
        spinner spBeltW "Belt width" range:[1, 1e6, 300] type:#worldunits
        spinner spThick "Belt thickness" range:[0, 1e6, 80] type:#worldunits
        button btnCentre "Centre at selection" width:150
        spinner spCx "X" range:[-1e7, 1e7, 0] type:#worldunits across:3 fieldwidth:45
        spinner spCy "Y" range:[-1e7, 1e7, 0] type:#worldunits fieldwidth:45
        spinner spCz "Z" range:[-1e7, 1e7, 0] type:#worldunits fieldwidth:45
    )
    group "Asteroids"
    (
        spinner spMin "Min size" range:[0.01, 1e6, 10] type:#worldunits
        spinner spMax "Max size" range:[0.01, 1e6, 120] type:#worldunits
        spinner spDetail "Detail (1-6)" range:[1, 6, 4] type:#integer
        spinner spRough "Roughness" range:[0, 1, 0.45] scale:0.01
        spinner spCraters "Craters (max)" range:[0, 20, 7] type:#integer
        spinner spSeed "Seed" range:[0, 999999, 1] type:#integer
    )
    button btnGen "Generate" width:110 height:28 across:2
    button btnClear "Clear" width:110 height:28
    label lbInfo "" width:230

    on btnCentre pressed do
        if selection.count > 0 do
        (
            local c = selection.center
            spCx.value = c.x; spCy.value = c.y; spCz.value = c.z
        )
    on btnGen pressed do
    (
        local r = AsteroidGen.generate count:spCount.value minSize:(amin spMin.value spMax.value) maxSize:(amax spMin.value spMax.value) \
            fieldType:(if rbType.state == 2 then #belt else #sphere) centre:[spCx.value, spCy.value, spCz.value] \
            radius:spRadius.value beltWidth:spBeltW.value thickness:spThick.value detail:spDetail.value \
            roughness:spRough.value craters:spCraters.value rseed:spSeed.value
        lbInfo.text = (r[1] as string) + " asteroids, " + (r[3] as string) + " tris" + (if r[2] > 0 then (", " + r[2] as string + " no room") else "")
    )
    on btnClear pressed do
    (
        local n = AsteroidGen.clearField()
        lbInfo.text = "Removed " + n as string + " objects"
    )
)
if not (AsteroidGenNoDialog == true) do createDialog AsteroidGenRollout
