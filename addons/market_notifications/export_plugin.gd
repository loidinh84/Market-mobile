@tool
extends EditorPlugin

var _export_plugin: MarketNotificationsExportPlugin


func _enter_tree() -> void:
	_export_plugin = MarketNotificationsExportPlugin.new()
	add_export_plugin(_export_plugin)


func _exit_tree() -> void:
	if _export_plugin != null:
		remove_export_plugin(_export_plugin)
		_export_plugin = null


class MarketNotificationsExportPlugin extends EditorExportPlugin:
	const PLUGIN_NAME := "MarketNotifications"
	const AAR_REL_PATH := "market_notifications/bin/market-notifications.aar"
	const GOOGLE_SERVICES_PATHS := [
		"res://google-services.json",
		"res://android/build/google-services.json",
		"res://addons/market_notifications/google-services.json",
	]
	const GENERATED_VALUES_XML := "res://android/build/res/values/firebase_google_services.xml"

	func _get_name() -> String:
		return PLUGIN_NAME

	func _supports_platform(platform: EditorExportPlatform) -> bool:
		return platform is EditorExportPlatformAndroid

	func _get_android_libraries(platform: EditorExportPlatform, _debug: bool) -> PackedStringArray:
		if not _supports_platform(platform):
			return PackedStringArray()
		return PackedStringArray([AAR_REL_PATH])

	func _get_android_dependencies(platform: EditorExportPlatform, _debug: bool) -> PackedStringArray:
		if not _supports_platform(platform):
			return PackedStringArray()
		return PackedStringArray([
			"com.google.firebase:firebase-messaging:24.1.0",
		])

	func _export_begin(features: PackedStringArray, _is_debug: bool, _path: String, _flags: int) -> void:
		if not features.has("android"):
			return
		_sync_google_services_xml()

	func _sync_google_services_xml() -> void:
		# Chỉ tạo file XML khi đã cài Android Build Template (res://android/build/res/values)
		if not DirAccess.dir_exists_absolute("res://android/build/res"):
			return

		var source_path := ""
		for candidate in GOOGLE_SERVICES_PATHS:
			if FileAccess.file_exists(candidate):
				source_path = candidate
				break

		if source_path.is_empty():
			# Xóa file cũ nếu user đã gỡ google-services.json
			if FileAccess.file_exists(GENERATED_VALUES_XML):
				DirAccess.remove_absolute(GENERATED_VALUES_XML)
			return

		var raw_text := FileAccess.get_file_as_string(source_path)
		var parsed = JSON.parse_string(raw_text)
		if typeof(parsed) != TYPE_DICTIONARY:
			push_warning("[MarketNotifications] Không đọc được JSON hợp lệ từ " + source_path)
			return

		var project_info: Dictionary = parsed.get("project_info", {})
		var clients: Array = parsed.get("client", [])
		if clients.is_empty():
			push_warning("[MarketNotifications] google-services.json không có mục client nào.")
			return

		var selected_client: Dictionary = clients[0]
		for c in clients:
			if typeof(c) == TYPE_DICTIONARY:
				var cinfo: Dictionary = c.get("client_info", {})
				var ainfo: Dictionary = cinfo.get("android_client_info", {})
				if str(ainfo.get("package_name", "")) == "com.clashofturf.app":
					selected_client = c
					break

		var client_info: Dictionary = selected_client.get("client_info", {})
		var api_keys: Array = selected_client.get("api_key", [])
		var project_id := str(project_info.get("project_id", "")).strip_edges()
		var project_number := str(project_info.get("project_number", "")).strip_edges()
		var storage_bucket := str(project_info.get("storage_bucket", "")).strip_edges()
		var firebase_url := str(project_info.get("firebase_url", "")).strip_edges()
		var app_id := str(client_info.get("mobilesdk_app_id", "")).strip_edges()
		var api_key := ""
		if not api_keys.is_empty() and typeof(api_keys[0]) == TYPE_DICTIONARY:
			api_key = str(api_keys[0].get("current_key", "")).strip_edges()

		if project_id.is_empty() or project_number.is_empty() or app_id.is_empty() or api_key.is_empty():
			push_warning("[MarketNotifications] google-services.json thiếu trường bắt buộc (project_id / project_number / mobilesdk_app_id / api_key).")
			return

		DirAccess.make_dir_recursive_absolute("res://android/build/res/values")

		var lines := PackedStringArray([
			"<?xml version=\"1.0\" encoding=\"utf-8\"?>",
			"<!-- Tự động sinh từ google-services.json bởi MarketNotificationsExportPlugin -->",
			"<resources>",
			"    <string name=\"gcm_defaultSenderId\" translatable=\"false\">%s</string>" % _xml_escape(project_number),
			"    <string name=\"google_api_key\" translatable=\"false\">%s</string>" % _xml_escape(api_key),
			"    <string name=\"google_app_id\" translatable=\"false\">%s</string>" % _xml_escape(app_id),
			"    <string name=\"project_id\" translatable=\"false\">%s</string>" % _xml_escape(project_id),
		])
		if not storage_bucket.is_empty():
			lines.append("    <string name=\"google_storage_bucket\" translatable=\"false\">%s</string>" % _xml_escape(storage_bucket))
		if not firebase_url.is_empty():
			lines.append("    <string name=\"firebase_database_url\" translatable=\"false\">%s</string>" % _xml_escape(firebase_url))
		lines.append("</resources>")

		var out := FileAccess.open(GENERATED_VALUES_XML, FileAccess.WRITE)
		if out != null:
			out.store_string("\n".join(lines) + "\n")
			out.close()
			print("[MarketNotifications] Đã đồng bộ cấu hình Firebase vào ", GENERATED_VALUES_XML)
		else:
			push_warning("[MarketNotifications] Không ghi được " + GENERATED_VALUES_XML)

	func _xml_escape(value: String) -> String:
		return value.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;").replace("\"", "&quot;").replace("'", "\\'")
