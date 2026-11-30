@tool
extends EditorExportPlugin
## The single-exe Windows build (scripts/export-demo.sh). Godot's own "dotnet/embed_build_outputs" packs the game's
## .NET publish output into the pack under res://.godot/mono/publish/<arch>/ (with a .dotnet-publish-manifest), and an
## exported .NET game that finds that folder copies it to its cache folder and runs from there (modules/mono,
## godotsharp_dirs.cpp). Godot's own publish step cannot run on the build machine (see export-demo.sh), so the script
## publishes the project itself, writes the manifest as Godot does, and names the folders here:
##   ONI_EMBED_DOTNET="x86_64=/path/to/publish[;arm64=/other/path]"
## Without that variable (every editor session and every other export) this plugin adds nothing.


func _get_name() -> String:
	return "OniEmbedDotnet"


func _export_begin(_features: PackedStringArray, _is_debug: bool, _path: String, _flags: int) -> void:
	var spec := OS.get_environment("ONI_EMBED_DOTNET")
	if spec.is_empty():
		return
	for pair in spec.split(";", false):
		var parts := pair.split("=", true, 1)
		if parts.size() != 2 or not DirAccess.dir_exists_absolute(parts[1]):
			push_error("oni_export: bad ONI_EMBED_DOTNET entry '%s'" % pair)
			continue
		if not FileAccess.file_exists(parts[1].path_join(".dotnet-publish-manifest")):
			push_error("oni_export: no .dotnet-publish-manifest in %s" % parts[1])
			continue
		var count := _add_folder(parts[1], "res://.godot/mono/publish/%s" % parts[0])
		print("oni_export: embedded %d files for %s from %s" % [count, parts[0], parts[1]])


func _add_folder(folder: String, target: String) -> int:
	var dir := DirAccess.open(folder)
	if dir == null:
		push_error("oni_export: cannot read %s" % folder)
		return 0
	dir.include_hidden = true
	var count := 0
	for file in dir.get_files():
		add_file(target.path_join(file), FileAccess.get_file_as_bytes(folder.path_join(file)), false)
		count += 1
	for sub in dir.get_directories():
		count += _add_folder(folder.path_join(sub), target.path_join(sub))
	return count
