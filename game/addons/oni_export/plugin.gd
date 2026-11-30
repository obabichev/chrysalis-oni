@tool
extends EditorPlugin
## Registers the export plugin of embed_dotnet.gd (editor only; a game run never loads this).

var _export: EditorExportPlugin


func _enter_tree() -> void:
	_export = preload("embed_dotnet.gd").new()
	add_export_plugin(_export)


func _exit_tree() -> void:
	remove_export_plugin(_export)
	_export = null
