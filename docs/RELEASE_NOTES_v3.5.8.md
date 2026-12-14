# Luma-ToolKit v3.5.8 — hotfix: sidebar, language switching, tools & themes

## Исправлено

- У категорий в боковом меню шрифт и размер теперь совпадают с основными пунктами навигации; счётчик вынесен в отдельную колонку, чтобы не накладываться на название.
- Поиск Rufus/Ventoy учитывает активную библиотеку `Programs/`, включая `BootTools/Rufus/Portable/rufus.exe` и `BootTools/Ventoy/Portable/Ventoy2Disk.exe`. Версионные имена EXE поддерживаются; вместо медленного обхода всего накопителя проверяются целевые папки.
- Исправлена причина `InvalidOperationException: Collection was modified` при смене языка: окна и logical tree перечисляются по снимкам, переживая синхронное обновление UI.
- Применение тем ускорено: палитра собирается вне активного resource tree и устанавливается одной заменой merged dictionary.
- Liquid Glass для macOS теперь сохраняет полупрозрачные поверхности; используется DWM system backdrop на Windows 11 22H2+ и Acrylic/blur fallback на поддерживаемых старых Windows. При High Contrast или отключённой прозрачности остаётся непрозрачный fallback.

## Регрессионные тесты

- Проверка размера шрифта и неперекрывающейся компоновки категорий меню.
- Поиск Rufus/Ventoy в активном `Programs/BootTools/.../Portable`, приоритет активной библиотеки и версионные имена файлов.
- Проверка пакетной замены палитры и наличия Acrylic fallback.

Windows Release build, тесты и WPF startup smoke test будут указаны после CI для версии 3.5.8.

## Загрузка и обновление

Релиз содержит standalone `Luma-ToolKit-v3.5.8.exe`, portable ZIP и `SHA256SUMS.txt`. Замените приложение или распакуйте ZIP. Существующие пользовательские данные на накопителях не удаляются и не перемещаются автоматически.
