# Luma-ToolKit v3.5.9 — упрощённая навигация по каталогу

## Изменения

- Удалён пункт «Каталог программ» из боковой панели.
- Категории каталога оформлены тем же стилем и размером, что основные разделы «Браузеры и поиск», «Visual C++ Runtimes», «Скрипты» и «WindowsTweaker».
- Категории остаются интерактивными пунктами навигации: выбор обновляет активный фильтр, открывает каталог и сохраняется в настройках. Остальные разделы продолжают переключаться независимо от выбранного фильтра.

## Регрессионные проверки

- Проверяется отсутствие удалённого пункта в меню.
- Проверяется, что категории используют общий стиль навигации, активное состояние и `SelectCategoryCommand`.

Windows Release build, WPF startup smoke test и все тесты прошли в CI workflow [`49336991508`](https://github.com/JohnBirlich/Luma-ToolKit/actions/runs/49336991508): **185 passed, 0 failed, 0 skipped**.

SHA-256 опубликованных артефактов: portable ZIP `213052c89b9e9dba570dfc0cc4b1d71ba48b6212fa03902c4a7bd9fd00e1efcc`; standalone EXE `493b5c8fed862066e426f96ec02cc84fefcffd0ee84931301e8d6f9f5506214d`.

Загрузка: [релиз v3.5.9](https://github.com/JohnBirlich/Luma-ToolKit/releases/tag/v3.5.9) — standalone EXE, portable ZIP и `SHA256SUMS.txt`.
