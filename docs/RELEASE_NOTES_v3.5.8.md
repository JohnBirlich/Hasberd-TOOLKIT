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

Windows Release build, WPF startup smoke test и все тесты прошли в CI workflow [`49327734503`](https://github.com/JohnBirlich/Luma-ToolKit/actions/runs/49327734503): **185 passed, 0 failed, 0 skipped**.

SHA-256 опубликованных артефактов: portable ZIP `40e25c4b3bf9498a50869a67bca39b54679a93bbcbb69cf3a7d0b2818f56c3cc`; standalone EXE `9f5156356d73c464b3ff90e85b0508853b61341ef65b69cb8746984d9a09bea3`.

## Загрузка и обновление

Релиз содержит standalone `Luma-ToolKit-v3.5.8.exe`, portable ZIP и `SHA256SUMS.txt`. Замените приложение или распакуйте ZIP. Существующие пользовательские данные на накопителях не удаляются и не перемещаются автоматически.
