# Luma-ToolKit v3.5.1 — Hotfix запуска приложения

## Исправлено

- Исправлен сбой старта WPF-приложения, при котором процесс завершался до создания окна с `System.Windows.Markup.XamlParseException`.
- В `Themes/Colors.xaml` удалены три повторных объявления (`BrushSuccessDim`, `BrushWarningDim`, `BrushDangerDim`); определения ресурсов сохранены в исходном блоке палитры.

## Проверки

- Добавлен регрессионный тест, который проверяет уникальность ключей ресурсов `Colors.xaml`.
- Windows CI запускает собранный single-file EXE и подтверждает появление главного окна.
- Windows Release CI: **172 passed, 0 failed, 0 skipped**; startup smoke test прошёл.

## Обновление

Замените исполняемый файл на `Luma-ToolKit-v3.5.1.exe` либо используйте portable ZIP. Сохранённые пользовательские настройки не изменяются.
