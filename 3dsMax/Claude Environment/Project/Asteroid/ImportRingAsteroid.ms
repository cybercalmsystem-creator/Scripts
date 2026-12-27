-- Loads the stone ring made by RingLowPoly.cs into the scene asteroid.max: the light mesh (layer "asteroids"), its two far levels
-- (layer "asteroids_LOD", hidden) and the detailed surface (layer "asteroids_highpoly", hidden). The scene is NOT saved.
-- Needs ImportLowPolyAsteroids.ms (lowLayer, lowMaterial, lowObject) to be run first. The ring faces the Front view.
fn importRing spot:[13400, 0, 4600] =
(
	local n = "asteroid_ring"
	if (getNodeByName n) != undefined then return (n + " is already here")
	local m = lowMaterial n
	local r = ""
	for s in #("", "_LOD1", "_LOD2", "_highpoly") do
	(
		local o = lowObject (n + s) (n + s)
		o.material = m
		(if s == "" then lowLayer "asteroids" false else if s == "_highpoly" then lowLayer "asteroids_highpoly" true else lowLayer "asteroids_LOD" true).addNode o
		o.pos = spot
		if s == "_highpoly" do convertToPoly o
		r += o.name + " " + (getPolygonCount o)[1] as string + " " + (o.max - o.min) as string + "; "
	)
	showTextureMap m true
	r
)
