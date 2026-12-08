# App icon

- Source: [`apps/agent-macos/Resources/AppIcon.svg`](../../apps/agent-macos/Resources/AppIcon.svg) → `AppIcon.icns` (macOS app + DMG)
- `AppIcon.ico`: Windows agent `.exe` and installer, generated from the `.icns`:
  ```bash
  sips -s format png -z 256 256 apps/agent-macos/Resources/AppIcon.icns --out /tmp/icon.png
  sips -s format ico /tmp/icon.png --out assets/icons/AppIcon.ico
  ```
- `AppIcon.png`: README and docs.
