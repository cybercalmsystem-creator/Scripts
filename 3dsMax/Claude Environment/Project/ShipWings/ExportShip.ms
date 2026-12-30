/*  ExportShip.ms  —  выгрузка корабля sp_02 со створками и рычагами в FBX для Unity (сцена asteroid)

    Исходные объекты не меняются: экспортируются временные копии, потом они удаляются.
    В FBX: sp_02 в нуле, wing_1..4 и arm_1..8 дочерние к нему, движение запечено на каждый кадр шкалы.
    Перед запуском задать путь:  global ExportShip_Path = "D:/.../sp_02.fbx"
*/
(
	global ExportShip_Path, ExportShip_Info = ""
	local bodyName = "sp_02", parts = for i = 1 to 4 collect "wing_" + i as string
	join parts (for i = 1 to 8 collect "arm_" + i as string)
	local body = getNodeByName bodyName, src = #(body), i, f, k
	for n in parts do append src (getNodeByName n)
	if ExportShip_Path == undefined then ExportShip_Info = "не задан ExportShip_Path"
	else if findItem src undefined > 0 then ExportShip_Info = "не найдены части корабля"
	else (
		local sel = selection as array, was = sliderTime, dirty = getSaveRequired(), old = #()
		local want = #(#("Animation", true), #("BakeAnimation", true), #("BakeFrameStart", animationRange.start.frame as integer), #("BakeFrameEnd", animationRange.end.frame as integer),
			#("BakeFrameStep", 1), #("BakeResampleAnimation", true), #("SmoothingGroups", true), #("Cameras", false), #("Lights", false), #("EmbedTextures", false), #("UpAxis", "Y"), #("ShowWarnings", false), #("GenerateLog", false))
		theHold.Suspend()
		disableSceneRedraw()
		try (
			sliderTime = animationRange.start
			local rest = for o in src collect o.transform, tmp = #(), start = #()
			for i = 1 to src.count do (
				local c = copy src[i]; c.parent = undefined
				c.transform.controller = prs(); c.transform = rest[i]
				convertToPoly c
				WorldAlignPivot c; append tmp c; append start c.transform
			)
			local zero = rest[1].row4, i0 = inverse rest[1]
			-- where every part is at each frame, seen from the body
			for i = 2 to tmp.count do (
				local c = tmp[i], fix = inverse rest[i]
				c.rotation.controller = Linear_Rotation(); c.position.controller = Linear_Position()
				animate on for f = animationRange.start to animationRange.end do at time f (
					local move = fix * src[i].transform * inverse src[1].transform * rest[1]
					c.transform = start[i] * move * (transMatrix -zero)
				)
			)
			tmp[1].pos = [0,0,0]
			for i = 2 to tmp.count do tmp[i].parent = tmp[1]
			for i = 1 to tmp.count do (tmp[i].name = src[i].name; tmp[i].isHidden = false)
			for w in want do (append old #(w[1], FBXExporterGetParam w[1]); FBXExporterSetParam w[1] w[2])
			select tmp
			local ok = exportFile ExportShip_Path #noPrompt selectedOnly:true using:FBXEXP
			ExportShip_Info = "экспорт " + ok as string + ", частей " + tmp.count as string
			clearSelection(); delete tmp
		) catch (ExportShip_Info = "ошибка: " + getCurrentException())
		for w in old where w[2] != undefined do try (FBXExporterSetParam w[1] w[2]) catch ()
		enableSceneRedraw()
		theHold.Resume()
		sliderTime = was; select sel; setSaveRequired dirty; redrawViews()
	)
)
