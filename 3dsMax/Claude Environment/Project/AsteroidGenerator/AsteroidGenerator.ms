/*  Генератор астероида для 3ds Max (MAXScript)
    ---------------------------------------------
    Каждое нажатие «Создать астероид» добавляет в сцену ОДИН новый уникальный астероид
    (предыдущие остаются). «Перестроить последний» пересобирает последний созданный астероид
    с текущими настройками на том же месте - удобно подбирать вид.

    Настройки:
      Объём        - диаметр и вытянутость (от почти шара до продолговатой глыбы);
      Рельефность  - неровность поверхности, число кратеров и их глубина;
      Топология    - тип сетки (треугольники: геосфера / квады: квадросфера) и плотность;
      Текстуры     - слоты Albedo и Normal (Physical Material, Normal Bump; флаг DirectX = flip G),
                     повтор UV. Без файлов ставится процедурный каменный материал.

    Запуск: Scripting > Run Script... - откроется окно.
    Из кода:  AsteroidGen.create diameter:200 elongation:0.5 roughness:0.45 craters:7 quads:true density:5 \
                                 albedo:@"C:\tex\rock_albedo.png" normal:@"C:\tex\rock_normal.png" rseed:7
*/

struct AsteroidGenStruct
(
    prefix = "Asteroid_",
    layerName = "Asteroids",
    procMatName = "Asteroid_Rock",
    lastObj = undefined,

    -- ---------- base sphere, radius 1, as Editable Poly ----------
    fn baseShape quads density =
    (
        local o
        if quads then
        (
            -- quad sphere: a subdivided cube pushed onto a sphere (even quads, no poles)
            local n = density * 2
            o = Box length:2.0 width:2.0 height:2.0 lengthsegs:n widthsegs:n heightsegs:n
            convertToPoly o
            for i = 1 to (polyop.getNumVerts o) do
            (
                local p = (polyop.getVert o i) - [0, 0, 1]    -- box sits on z = 0: centre it
                local x = p.x, y = p.y, z = p.z
                polyop.setVert o i [x * sqrt (1.0 - y*y/2.0 - z*z/2.0 + y*y*z*z/3.0), \
                                    y * sqrt (1.0 - z*z/2.0 - x*x/2.0 + z*z*x*x/3.0), \
                                    z * sqrt (1.0 - x*x/2.0 - y*y/2.0 + x*x*y*y/3.0)]
            )
        )
        else
        (
            -- triangle sphere: geodesic (even triangles)
            o = GeoSphere radius:1.0 segs:(density * 2) baseType:2 smooth:false
            convertToPoly o
        )
        o
    ),

    -- ---------- lumps, ridges and craters, then size ----------
    fn shapeRock o diameter elongation roughness craterCount craterDepth =
    (
        local seedOffset = random [-50, -50, -50] [50, 50, 50]
        local e = elongation
        local sx = 1.0 + e * (random 0.0 0.6), sy = 1.0 - e * (random 0.0 0.35), sz = 1.0 - e * (random 0.1 0.5)
        local rad = diameter * 0.5

        local cDir = #(), cRad = #(), cDep = #()
        for i = 1 to craterCount do
        (
            append cDir (normalize (random [-1,-1,-1] [1,1,1]))
            append cRad (random 0.14 0.45)
            append cDep ((random 0.07 0.2) * craterDepth)
        )

        for i = 1 to (polyop.getNumVerts o) do
        (
            local p = normalize (polyop.getVert o i)
            local q = p + seedOffset
            local n0 = noise3 (q * 0.7 + [7.1, 2.9, 31.5])            -- whole chunks: irregular silhouette
            local n1 = noise3 (q * 1.6)
            local n2 = noise3 (q * 3.6 + [17.3, 5.1, 9.7])
            local n3 = noise3 (q * 8.5 + [3.3, 41.2, 13.9])
            local ridge = 1.0 - 2.0 * abs (noise3 (q * 2.4 + [11.0, 23.0, 5.0]))   -- ridges and cracks
            local r = 1.0 + roughness * (0.6 * n0 + 0.55 * n1 + 0.3 * n2 + 0.16 * n3 + 0.12 * ridge)
            for c = 1 to craterCount do
            (
                local ang = acos (amin 1.0 (amax -1.0 (dot p cDir[c])))
                local d = (degToRad ang) / cRad[c]                       -- 0 centre .. 1 rim
                if d < 1.6 do
                (
                    if d < 1.0 then r -= cDep[c] * (1.0 - d * d)          -- bowl
                    else r += cDep[c] * 0.45 * exp (-(((d - 1.0) / 0.2) ^ 2))   -- raised rim
                )
            )
            polyop.setVert o i ([p.x * sx, p.y * sy, p.z * sz] * (r * rad))
        )
        o
    ),

    fn proceduralMaterial =
    (
        for x in sceneMaterials where x.name == procMatName do return x
        local mtl = PhysicalMaterial name:procMatName
        mtl.roughness = 0.88
        mtl.reflectivity = 0.35
        local grain = Noise name:"Asteroid_Grain" type:1 size:6.0 levels:6.0
        grain.color1 = color 70 65 60
        grain.color2 = color 125 118 108
        mtl.base_color_map = grain
        mtl.bump_map = Noise name:"Asteroid_Bump" type:2 size:3.0 levels:5.0
        mtl.bump_map_amt = 0.6
        mtl
    ),

    -- Physical Material with the Albedo and Normal slots (either may be empty)
    fn textureMaterial matName albedo normal normalDX =
    (
        local mtl = PhysicalMaterial name:matName
        mtl.base_color = color 255 255 255
        mtl.roughness = 0.85
        mtl.reflectivity = 0.4
        if albedo != "" and doesFileExist albedo do
        (
            local bt = Bitmaptexture filename:albedo name:(matName + "_Albedo")
            mtl.base_color_map = bt
            showTextureMap mtl bt true
        )
        if normal != "" and doesFileExist normal do
        (
            local nt = Bitmaptexture name:(matName + "_NormalMap")
            nt.bitmap = openBitmap normal gamma:1.0          -- normal maps are linear data
            nt.filename = normal
            local nb = Normal_Bump name:(matName + "_Normal")
            nb.normal_map = nt
            nb.flipgreen = normalDX                          -- DirectX normal maps: Y down
            mtl.bump_map = nb
            mtl.bump_map_amt = 1.0
        )
        mtl
    ),

    -- one asteroid; replaceObj: rebuild that object in place (same name and transform)
    fn create diameter:200.0 elongation:0.5 roughness:0.45 craters:7 craterDepth:1.0 quads:false density:5 \
              albedo:"" normal:"" normalDX:false tiling:1.0 rseed:1 pos:[0, 0, 0] replaceObj:undefined =
    (
        seed rseed
        local tm = undefined, nm = undefined, par = undefined
        if replaceObj != undefined and isValidNode replaceObj do
        (
            tm = replaceObj.transform; nm = replaceObj.name; par = replaceObj.parent
            delete replaceObj
        )

        local o
        with undo off with redraw off
        (
            o = baseShape quads (amax 1 (amin 10 density))
            shapeRock o diameter elongation roughness (amax 0 craters) craterDepth

            -- soft lumps, sharp only at real edges
            o.autoSmoothThreshold = 60.0
            polyop.setFaceSelection o #all
            o.EditablePoly.autosmooth()
            polyop.setFaceSelection o #{}

            -- UVs for the texture slots
            addModifier o (Uvwmap maptype:2 utile:tiling vtile:tiling)
            convertToPoly o
        )

        o.name = if nm != undefined then nm else uniqueName prefix
        if tm != undefined then o.transform = tm else o.pos = pos
        if par != undefined do o.parent = par
        o.wirecolor = color 110 100 90
        o.material = if albedo == "" and normal == "" then proceduralMaterial() \
                     else textureMaterial (o.name + "_Mat") albedo normal normalDX

        local lay = LayerManager.getLayerFromName layerName
        if lay == undefined do lay = LayerManager.newLayerFromName layerName
        lay.addNode o

        lastObj = o
        select o
        redrawViews()
        o
    )
)
global AsteroidGen = AsteroidGenStruct()

-- ---------------- окно ----------------
try (destroyDialog AsteroidGenRollout) catch ()
rollout AsteroidGenRollout "Генератор астероида" width:280
(
    local albedoPath = "", normalPath = ""
    local imgTypes = "Изображения|*.png;*.jpg;*.jpeg;*.tga;*.tif;*.tiff;*.exr;*.bmp;*.dds|Все файлы|*.*|"

    group "Объём"
    (
        spinner spDiam "Диаметр" range:[0.01, 1e6, 200] type:#worldunits
        spinner spElong "Вытянутость" range:[0, 1, 0.5] scale:0.01
    )
    group "Рельефность"
    (
        spinner spRough "Неровность" range:[0, 1, 0.45] scale:0.01
        spinner spCraters "Кратеры" range:[0, 30, 7] type:#integer
        spinner spCrDepth "Глубина кратеров" range:[0, 3, 1] scale:0.05
    )
    group "Топология"
    (
        radiobuttons rbMesh "Сетка" labels:#("Треугольники", "Квады") default:1 columns:2
        spinner spDensity "Плотность" range:[1, 10, 5] type:#integer
        label lbPolys "" align:#left
    )
    group "Текстуры"
    (
        button btnAlb "Albedo: нет" width:215 across:2 align:#left
        button btnAlbX "x" width:24 align:#right tooltip:"Убрать Albedo"
        button btnNrm "Normal: нет" width:215 across:2 align:#left
        button btnNrmX "x" width:24 align:#right tooltip:"Убрать Normal"
        checkbox cbDX "Normal в формате DirectX (flip G)"
        spinner spTile "Повтор UV" range:[0.01, 100, 1] scale:0.1
    )
    group "Случайность"
    (
        checkbox cbNewSeed "Новый seed при создании" checked:true
        spinner spSeed "Seed" range:[0, 999999, 1] type:#integer
    )
    checkbox cbAtSel "Ставить в центр выделения"
    button btnCreate "Создать астероид" width:260 height:32
    button btnRebuild "Перестроить последний" width:260
    label lbInfo "" align:#left

    fn updatePolys =
    (
        local n = spDensity.value * 2
        lbPolys.text = if rbMesh.state == 2 then ("Граней: " + (6 * n * n) as string + " квадов")
                       else ("Граней: " + (20 * n * n) as string + " треугольников")
    )
    fn doCreate replaceObj =
    (
        local p = [0, 0, 0]
        if replaceObj == undefined and cbAtSel.checked and selection.count > 0 do p = selection.center
        local o = AsteroidGen.create diameter:spDiam.value elongation:spElong.value roughness:spRough.value \
            craters:spCraters.value craterDepth:spCrDepth.value quads:(rbMesh.state == 2) density:spDensity.value \
            albedo:albedoPath normal:normalPath normalDX:cbDX.checked tiling:spTile.value rseed:spSeed.value \
            pos:p replaceObj:replaceObj
        lbInfo.text = o.name + ": " + (polyop.getNumFaces o) as string + " граней, seed " + spSeed.value as string
    )

    on AsteroidGenRollout open do updatePolys()
    on spDensity changed v do updatePolys()
    on rbMesh changed s do updatePolys()

    on btnAlb pressed do
    (
        local f = getOpenFileName caption:"Текстура Albedo" types:imgTypes
        if f != undefined do (albedoPath = f; btnAlb.text = "Albedo: " + filenameFromPath f)
    )
    on btnAlbX pressed do (albedoPath = ""; btnAlb.text = "Albedo: нет")
    on btnNrm pressed do
    (
        local f = getOpenFileName caption:"Текстура Normal" types:imgTypes
        if f != undefined do (normalPath = f; btnNrm.text = "Normal: " + filenameFromPath f)
    )
    on btnNrmX pressed do (normalPath = ""; btnNrm.text = "Normal: нет")

    on btnCreate pressed do
    (
        if cbNewSeed.checked do spSeed.value = random 1 999999
        doCreate undefined
    )
    on btnRebuild pressed do
    (
        if AsteroidGen.lastObj != undefined and isValidNode AsteroidGen.lastObj then doCreate AsteroidGen.lastObj
        else lbInfo.text = "Нет созданного астероида"
    )
)
if not (AsteroidGenNoDialog == true) do createDialog AsteroidGenRollout
