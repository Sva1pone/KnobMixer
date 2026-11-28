# KnobMixer design

KnobMixer connects a physical keyboard wheel to application audio. The interface introduces that interaction before presenting configuration.

## Navigation

- Знакомство: purpose, current bindings and two illustrated steps.
- Управление: wheel bindings, application groups and shortcuts, grouped into three tabs.
- Плашка: appearance, placement and event preferences. The actual overlay stays on the selected display while its preview is enabled.
- Настройки: appearance of the app, startup and recovery tools.

The sidebar contains navigation and version information. Group editing and audio configuration belong inside Управление.

## Palette and typography

Light: page `#F4F3F5`, paper `#FCFBFD`, soft `#ECE7F2`, text `#29272E`, secondary `#716B78`, accent `#8270AA`, primary button `#786393`.

Dark: page `#323137`, paper `#3C3A42`, soft `#49434F`, text `#F1EDF5`, secondary `#C0B9C6`, accent `#B9A6D3`.

The overlay uses a medium charcoal surface, pale text, restrained lavender and desaturated rose for mute. Use Segoe UI Variable or Segoe UI, 30 px main headings, 18 px section headings, 14 px body and 11–12 px supporting text. Keep one clear visual focus per section.

## Brand

The mark depicts a knurled rotary wheel beside keyboard keys. The transparent metallic artwork in `Assets/Brand/Knob.png` supplies both the app mark and the multi-resolution application icon. Preserve the silver brushed top, knurled rim and two separate keycaps. Keep the approved three-dimensional appearance.

## Motion

An overlay response combines a directional satin light wave, a gentle surface response and a readable static state. Volume contour motion follows rotation; track content slides and crossfades; the application selection indicator glides between rows. Use muted light rather than neon bloom or flashing. Respect both the animation preference and Windows reduced motion.

Preview is pinned while the editor is visible and preview is enabled. Placement, scale and offsets update the real overlay immediately. Dragging commits offsets in device-independent coordinates. Closing or leaving the editor releases preview without leaving an orphan window.

## Images and verification

The welcome illustrations are tightly framed captures rendered by the real WPF overlay. Generated design concepts are references, never shipped as interactive UI or represented as application screenshots.

Keep audio rules, keyboard routing, notification provenance and placement calculations outside presentation code. Automatic track notification preferences must never suppress feedback from a manual media command, including delayed metadata updates.
