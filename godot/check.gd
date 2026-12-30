extends Node3D
## Loads every export in rocks/, compares it with its JSON, walks a person through arches, into caves and along cliffs, and takes pictures.
##   badrocks batch godot/check.json --godot
##   godot --path godot --import   and then   godot --path godot

const WALK := 3.0
## Rolled, dripped or molten kinds have a texture without edges in the stylized style.
const SMOOTH := ["cobble", "concretion", "pillow_lava", "lava_flow", "stalactite", "stalagmite", "cave_column", "flowstone", "tufa_tower", "travertine", "meteorite", "hive_rock", "vent_rocks"]
var failures := 0
var camera := Camera3D.new()
var sun := DirectionalLight3D.new()
var ground := StaticBody3D.new()
var person := CharacterBody3D.new()

func _ready() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://shots"))
	_scenery()
	var all: Array[Dictionary] = []
	for file in DirAccess.get_files_at("res://rocks"):
		if file.ends_with(".rock.json"):
			var d := _read("res://rocks/" + file)
			d.id = file.trim_suffix(".rock.json")
			all.append(d)
	_expect(all.size() > 0, "there is nothing in rocks/")
	for d in all: await _check(d)
	await _cliffs(all.filter(func(d: Dictionary) -> bool: return d.has("ends")))
	_materials(all)
	print("%d exports. RESULT %s, %d problems" % [all.size(), "ok" if failures == 0 else "FAILED", failures])
	get_tree().quit(0 if failures == 0 else 1)

func _expect(ok: bool, text: String) -> void:
	if ok: return
	failures += 1
	print("  PROBLEM ", text)

func _vector(a: Array) -> Vector3: return Vector3(a[0], a[1], a[2])
func _read(path: String) -> Dictionary: return JSON.parse_string(FileAccess.get_file_as_string(path))
func _load(file: String) -> Node3D:
	var model: Node3D = load("res://rocks/" + file).instantiate()
	add_child(model)
	return model

func _check(d: Dictionary) -> void:
	var low: bool = d.rock.style == "lowpoly"
	for level: int in d.levels.size():
		var told: Dictionary = d.levels[level]
		var model := _load(told.model)
		var meshes := model.find_children("*", "MeshInstance3D", true, false)
		_expect(meshes.size() == 1, "%s has %d meshes" % [told.model, meshes.size()])
		var m: MeshInstance3D = meshes[0]
		_expect(m.mesh.get_faces().size() / 3 == int(told.triangles), "%s: %d triangles, the json says %d" % [told.model, m.mesh.get_faces().size() / 3, told.triangles])
		_expect(m.mesh.get_surface_count() == 1 + told.skins.size(), "%s has %d surfaces" % [told.model, m.mesh.get_surface_count()])
		for s: int in told.skins.size():
			var skin: String = told.skins.keys()[s]
			var over: BaseMaterial3D = m.mesh.surface_get_material(1 + s)
			_expect(m.mesh.surface_get_array_index_len(1 + s) / 3 == int(told.skins[skin]), "%s: the %s has other triangles" % [told.model, skin])
			_expect(over.vertex_color_use_as_albedo and (low or over.albedo_texture != null), "%s: the %s lost its colours" % [told.model, skin])
			_expect((over.transparency == BaseMaterial3D.TRANSPARENCY_ALPHA_SCISSOR) == (not low and skin in ["moss", "snow", "vein", "lining"]), "%s: the %s has the wrong kind of edge" % [told.model, skin])
			var shines: bool = d.has("glow") and skin in ["vein", "crystal", "lining"]
			_expect(over.emission_enabled == shines, "%s: the %s %s" % [told.model, skin, "does not shine" if shines else "shines"])
			if shines: _expect(over.emission_energy_multiplier >= 0.99 and (low or over.emission_texture != null), "%s: the light of the %s is wrong" % [told.model, skin])
		if d.has("ends"): m.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_DOUBLE_SIDED
		var material: BaseMaterial3D = m.mesh.surface_get_material(0)
		_expect(material.vertex_color_use_as_albedo, told.model + " lost its vertex colours")
		_expect(material.cull_mode == BaseMaterial3D.CULL_BACK, told.model + " is drawn from both sides")
		if not low:
			_expect(material.albedo_texture != null and material.normal_texture != null and material.roughness_texture != null, told.model + " lost a texture")
			_expect(material.texture_repeat, told.model + " does not repeat its texture")
		if level == 0:
			var box := m.global_transform * m.get_aabb()
			_expect(box.position.distance_to(_vector(d.bounds.min)) < 0.01 and box.end.distance_to(_vector(d.bounds.max)) < 0.01, "%s has other bounds: %s" % [d.id, box])
			_expect(m.get_meta("extras", {}).has("rock"), d.id + " does not say what it is")
			var shapes := model.find_children("*", "CollisionShape3D", true, false)
			_expect(shapes.size() == 1 and shapes[0].get_parent() is StaticBody3D, d.id + " is no static body")
			if shapes.size() == 1: _expect((shapes[0].shape is ConvexPolygonShape3D) == (d.collision.shape == "convex"), d.id + " has the wrong kind of collision")
			if d.rock.kind in ["arch", "natural_bridge", "stone_rings", "ribbed_arch"]: await _through(d)
			if d.rock.kind in ["sea_cave", "dolmen"]: await _into(d)
			if d.has("hangs"):
				# Its origin is at the ceiling.
				_expect(box.position.y < -d.recipe.height * 0.8 and box.end.y < d.recipe.height * 0.5, d.id + " does not hang")
				model.position.y = -box.position.y * 1.3
				box = m.global_transform * m.get_aabb()
			elif d.has("deposit"):
				# Dug free: standing on the ground instead of in it.
				_expect(absf(box.position.y + d.deposit.buried) < 0.03, d.id + " is buried at another depth")
				model.position.y = -box.position.y
				box = m.global_transform * m.get_aabb()
				await _mine(d, model)
			else: await _stands_on(d)
			await _shot_of(box, d.id)
		model.free()
	print("%s: %s" % [d.id, " / ".join(d.levels.map(func(l: Dictionary) -> String: return str(int(l.triangles))))])

## Falls onto the rock from above: it has to be solid from outside, and at the height at which it is drawn.
func _stands_on(d: Dictionary) -> void:
	await get_tree().physics_frame
	await get_tree().physics_frame
	var top := _vector(d.bounds.max).y
	var hits := 0
	var way := get_world_3d().direct_space_state
	for i in 25:
		var at := Vector3(d.bounds.max[0] * (i % 5 - 2) * 0.2, top + 2, d.bounds.max[2] * (i / 5 - 2) * 0.2)
		var hit := way.intersect_ray(PhysicsRayQueryParameters3D.create(at, at + Vector3.DOWN * (top + 1.99)))
		if not hit.is_empty() and hit.normal.y > 0 and hit.position.y <= top + maxf(0.1, top * 0.03): hits += 1
	# Some are thin, stand apart, or are open.
	_expect(hits >= 5, "%s: only %d of 25 rays from above hit it" % [d.id, hits])

## Swaps a deposit for its chunks, compares them, and breaks the upper ones off one after the other.
func _mine(d: Dictionary, model: Node3D) -> void:
	await get_tree().physics_frame
	await get_tree().physics_frame
	var way := get_world_3d().direct_space_state
	var high: float = model.position.y + d.bounds.max[1] + 2
	var before := []
	var rays := []
	for i in 100:
		var at := Vector3(d.bounds.max[0] * (i % 10 - 4.5) * 0.18, high, d.bounds.max[2] * (i / 10 - 4.5) * 0.18)
		rays.append(PhysicsRayQueryParameters3D.create(at, at + Vector3.DOWN * (high - 0.3)))
		before.append(way.intersect_ray(rays[i]))
	var pieces := _load(d.chunks.model)
	pieces.position = model.position
	_expect(pieces.find_children("chunk_*", "MeshInstance3D", true, false).size() == d.chunks.pieces.size(), d.id + " has another number of chunks")
	model.process_mode = Node.PROCESS_MODE_DISABLED
	for body: CollisionObject3D in model.find_children("*", "StaticBody3D", true, false): body.collision_layer = 0
	model.visible = false
	await get_tree().physics_frame
	await get_tree().physics_frame
	var same := 0
	var seen := 0
	for i in rays.size():
		var hit := way.intersect_ray(rays[i])
		if before[i].is_empty() or hit.is_empty(): continue
		seen += 1
		if absf(hit.position.y - before[i].position.y) < 0.3: same += 1
	_expect(seen > 40 and same > seen * 0.85, "%s: only %d of %d places are where the untouched deposit had them" % [d.id, same, seen])
	var box := AABB(Vector3(d.bounds.min[0], 0, d.bounds.min[2]) * 1.3, Vector3(d.bounds.max[0] - d.bounds.min[0], d.deposit.height, d.bounds.max[2] - d.bounds.min[2]) * 1.3)
	await _shot_of(box, d.id + "_whole", 0.8)
	# From the top down, as somebody would mine it. What breaks off falls and has to come to rest.
	var order: Array = d.chunks.pieces.duplicate()
	order.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return a.at[1] > b.at[1])
	var loose: Array[RigidBody3D] = []
	var fastest := 0.0
	for told: Dictionary in order.slice(0, 6):
		var mesh: MeshInstance3D = pieces.find_child(told.node, true, false)
		_expect(mesh != null and mesh.position.distance_to(_vector(told.at)) < 0.01, "%s: %s is not at its place" % [d.id, told.node])
		var shape: CollisionShape3D = mesh.find_children("*", "CollisionShape3D", true, false)[0]
		_expect(shape.shape is ConvexPolygonShape3D, told.node + " is not convex")
		var body := RigidBody3D.new()
		body.mass = told.volume * 2600
		add_child(body)
		body.global_position = mesh.global_position
		var solid := CollisionShape3D.new()
		solid.shape = shape.shape
		body.add_child(solid)
		var look := MeshInstance3D.new()
		look.mesh = mesh.mesh
		body.add_child(look)
		mesh.free()
		loose.append(body)
		body.linear_velocity = Vector3(told.at[0], 0, told.at[2]).normalized() * 2.5 + Vector3.UP
		for i in 40:
			await get_tree().physics_frame
			for b in loose: fastest = maxf(fastest, b.linear_velocity.length())
	_expect(fastest < 14, "%s: a chunk was thrown away at %.1f m/s" % [d.id, fastest])
	# Dropped in front of it, so that the hole and the broken sides show.
	for i in loose.size():
		loose[i].linear_velocity = Vector3.ZERO
		loose[i].global_position = Vector3(d.bounds.max[0] * (i - 2.5) * 0.5, 2.0, d.bounds.max[2] + 2.5)
		for wait in 50: await get_tree().physics_frame
	for i in 240: await get_tree().physics_frame
	var resting := loose.filter(func(b: RigidBody3D) -> bool: return b.linear_velocity.length() < 0.3 and b.global_position.y > 0).size()
	_expect(resting >= loose.size() - 1, "%s: only %d of %d loose chunks came to rest" % [d.id, resting, loose.size()])
	print("  %s: %d of %d places alike in chunks, 6 broken off, fastest %.1f m/s" % [d.id, same, seen, fastest])
	var lumps := _load(d.lumps.model)
	lumps.position = Vector3(0, 0.15, d.bounds.max[2] + 5)
	await _shot_of(box, d.id + "_mined", 0.8)
	for b in loose: b.free()
	lumps.free()
	pieces.free()
	model.visible = true

func _walk(to: Vector3, seconds: float) -> bool:
	for i in int(seconds * 60):
		await get_tree().physics_frame
		var way := (to - person.global_position) * Vector3(1, 0, 1)
		if way.length() < 0.25: return true
		var fall := person.velocity.y - 9.8 / 60
		person.velocity = way.normalized() * WALK + Vector3(0, 0.0 if person.is_on_floor() else fall, 0)
		person.move_and_slide()
	return false

func _through(d: Dictionary) -> void:
	var far := _vector(d.bounds.max).z + 1.5
	for i in 21:
		var x := (i / 2 + i % 2) * (0.2 if i % 2 == 0 else -0.2)
		person.global_position = Vector3(x, 0.05, far)
		person.velocity = Vector3.ZERO
		if await _walk(Vector3(x, 0, -far), far):
			print("  a person walks through %s at x = %.1f" % [d.id, x])
			return
	_expect(false, "nobody gets through " + d.id)

## A roof over the head, and room to get there from the front.
func _into(d: Dictionary) -> void:
	var far := _vector(d.bounds.max).z + 1.5
	for i in 21:
		var x := (i / 2 + i % 2) * (0.2 if i % 2 == 0 else -0.2)
		person.global_position = Vector3(x, 0.05, far)
		person.velocity = Vector3.ZERO
		if await _walk(Vector3(x, 0, 0), far):
			var above := person.global_position + Vector3.UP * 1.9
			if get_world_3d().direct_space_state.intersect_ray(PhysicsRayQueryParameters3D.create(above, above + Vector3.UP * 30)).is_empty(): continue
			print("  a person walks into %s at x = %.1f" % [d.id, x])
			person.global_position = Vector3(0, 0, -500) # out of the way of the next rock
			return
	_expect(false, "nobody gets into " + d.id)

## Puts pieces end to end as the JSON says, walks along the top and looks at the joints.
func _cliffs(pieces: Array) -> void:
	var groups := {}
	for d: Dictionary in pieces: groups.get_or_add([d.rock.type, d.rock.style, d.recipe.family], []).append(d)
	for key: Array in groups:
		var row: Array = groups[key]
		if row.size() < 2: continue
		var models: Array[Node3D] = []
		var path: Array[Vector3] = []
		var place := Transform3D.IDENTITY
		for d: Dictionary in row:
			var left := Transform3D(Basis(Vector3.UP, deg_to_rad(d.ends[0].turn)), _vector(d.ends[0].at))
			var right := Transform3D(Basis(Vector3.UP, deg_to_rad(d.ends[1].turn)), _vector(d.ends[1].at))
			var model := _load(d.levels[0].model)
			model.transform = place * left.affine_inverse()
			for m: MeshInstance3D in model.find_children("*", "MeshInstance3D", true, false): m.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_DOUBLE_SIDED # they have no backs
			models.append(model)
			var back := Vector3(0, 0, -d.recipe.depth * 0.3)
			path.append(place * back)
			path.append(model.transform * (back * 1.0))
			place = model.transform * right
		path.append(place * Vector3(-0.6, 0, -row[0].recipe.depth * 0.3))
		await get_tree().physics_frame
		await get_tree().physics_frame
		var high: float = row[0].recipe.height
		person.global_position = path[1] + Vector3.UP * (high + 0.3)
		person.velocity = Vector3.ZERO
		for i in range(2, path.size()): _expect(await _walk(path[i], 6), "%s: stuck on the way to %s at %s" % [key, path[i], person.global_position])
		_expect(person.global_position.y > high * 0.8, "%s: fell off the cliff" % [key])
		print("  a person walks along %d joined pieces of %s, %s" % [row.size(), key[0], key[1]])
		var box := AABB()
		for m in models: for v: MeshInstance3D in m.find_children("*", "MeshInstance3D", true, false): box = v.global_transform * v.get_aabb() if box.size == Vector3.ZERO else box.merge(v.global_transform * v.get_aabb())
		person.visible = true
		await _shot_of(box, "row_%s_%s" % [key[0], key[1]], 0.62)
		person.visible = false
		for m in models: m.free()

## Rocks of one type and style should need one texture set in memory, however many there are.
func _materials(all: Array[Dictionary]) -> void:
	var textures := {}
	var sets := {}
	for d in all:
		if d.rock.style == "lowpoly": continue
		sets[d.rock.type + d.rock.style + str(d.rock.style == "stylized" and d.rock.kind in SMOOTH)] = true
		var model := _load(d.levels[0].model)
		var m: MeshInstance3D = model.find_children("*", "MeshInstance3D", true, false)[0]
		textures[(m.mesh.surface_get_material(0) as BaseMaterial3D).albedo_texture.resource_path] = true
		model.free()
	_expect(textures.size() == sets.size(), "%d colour textures for %d kinds of rock" % [textures.size(), sets.size()])
	print("%d textured kinds of rock share %d colour textures" % [sets.size(), textures.size()])

# ---------------------------------------------------------------- pictures

func _shot_of(box: AABB, name_: String, near := 1.0) -> void:
	box = box.intersection(AABB(Vector3(-500, 0, -500), Vector3.ONE * 1000))
	var way := Vector3(0.55, 0.35, 0.85).normalized()
	camera.fov = 40
	sun.directional_shadow_max_distance = box.size.length() * 5
	camera.look_at_from_position(box.get_center() + way * box.size.length() * 1.6 * near, box.get_center())
	for i in 4: await get_tree().process_frame
	await RenderingServer.frame_post_draw
	get_viewport().get_texture().get_image().save_png("res://shots/%s.png" % name_)

func _scenery() -> void:
	var plane := MeshInstance3D.new()
	plane.mesh = PlaneMesh.new()
	plane.mesh.size = Vector2(400, 400)
	var floor_ := StandardMaterial3D.new()
	floor_.albedo_color = Color(0.36, 0.40, 0.30)
	plane.material_override = floor_
	ground.add_child(plane)
	var flat := CollisionShape3D.new()
	flat.shape = WorldBoundaryShape3D.new()
	ground.add_child(flat)
	add_child(ground)
	var capsule := CollisionShape3D.new()
	capsule.shape = CapsuleShape3D.new()
	capsule.shape.radius = 0.35
	capsule.shape.height = 1.8
	capsule.position.y = 0.9
	person.add_child(capsule)
	var body := MeshInstance3D.new()
	body.mesh = CapsuleMesh.new()
	body.mesh.radius = 0.35
	body.mesh.height = 1.8
	body.position.y = 0.9
	person.add_child(body)
	person.visible = false
	add_child(person)
	person.global_position = Vector3(0, 0, -500) # out of the way until needed
	sun.rotation_degrees = Vector3(-42, 34, 0)
	sun.shadow_enabled = true
	add_child(sun)
	var world := WorldEnvironment.new()
	world.environment = Environment.new()
	world.environment.background_mode = Environment.BG_SKY
	world.environment.sky = Sky.new()
	world.environment.sky.sky_material = ProceduralSkyMaterial.new()
	world.environment.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	world.environment.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	add_child(world)
	add_child(camera)
