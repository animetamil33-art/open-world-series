extends Control
var path := "res://scenes/Main.tscn"
var bar: ProgressBar
var status: Label
var frames := 0
func _ready():
 set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
 var bg = TextureRect.new()
 bg.texture = load("res://assets/home/city.png")
 bg.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
 bg.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_COVERED
 bg.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
 add_child(bg)
 var shade = ColorRect.new()
 shade.color = Color(0.01,0.06,0.08,0.55)
 shade.anchor_top = 0.83
 shade.anchor_bottom = 1
 shade.anchor_right = 1
 add_child(shade)
 var title = Label.new()
 title.text = "BILAL CITY"
 title.position = Vector2(30, 22)
 title.add_theme_font_size_override("font_size", 52)
 title.add_theme_color_override("font_shadow_color", Color(0,0,0,0.65))
 title.add_theme_constant_override("shadow_offset_x", 2)
 title.add_theme_constant_override("shadow_offset_y", 3)
 add_child(title)
 var center = CenterContainer.new()
 center.anchor_top = 0.83
 center.anchor_bottom = 1
 center.anchor_right = 1
 add_child(center)
 var column = VBoxContainer.new()
 column.custom_minimum_size = Vector2(560, 0)
 column.add_theme_constant_override("separation", 8)
 center.add_child(column)
 status = Label.new()
 status.text = "Loading game files..."
 status.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
 status.add_theme_font_size_override("font_size", 21)
 column.add_child(status)
 bar = ProgressBar.new()
 bar.custom_minimum_size = Vector2(560, 20)
 bar.show_percentage = true
 var fill = StyleBoxFlat.new()
 fill.bg_color = Color("b2ee22")
 fill.set_corner_radius_all(8)
 bar.add_theme_stylebox_override("fill",fill)
 var track = StyleBoxFlat.new()
 track.bg_color = Color("123c52")
 track.set_corner_radius_all(8)
 bar.add_theme_stylebox_override("background",track)
 column.add_child(bar)
 ResourceLoader.load_threaded_request(path)
func _process(_dt):
 frames += 1
 var progress = []
 var state = ResourceLoader.load_threaded_get_status(path, progress)
 if progress.size():
  bar.value = progress[0] * 100
 if "--owsloadingshot" in OS.get_cmdline_user_args() and frames == 15:
  get_viewport().get_texture().get_image().save_png("/downloads/b42-loading.png")
  get_tree().quit()
 if state == ResourceLoader.THREAD_LOAD_LOADED and frames > 2 and not "--owsloadingshot" in OS.get_cmdline_user_args():
  status.text = "Starting game..."
  bar.value = 100
  if frames > 4:
   get_tree().change_scene_to_packed(ResourceLoader.load_threaded_get(path))
 elif state == ResourceLoader.THREAD_LOAD_FAILED:
  status.text = "Could not load game files. Please reopen the game."
  set_process(false)
