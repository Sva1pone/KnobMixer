# Сборка для Microsoft Store

Для публикации KnobMixer в Store используется автономный пакет MSIX для x64. Пакет запускает настольное приложение в контексте текущего пользователя. Возможность `runFullTrust` нужна для клавиатурного перехвата и работы с аудиосессиями Windows. Автозапуск MSIX объявлен как задача Windows и по умолчанию выключен.

1. Создайте продукт Windows и зарезервируйте имя в [Partner Center](https://partner.microsoft.com/dashboard).
2. На странице Product identity возьмите `Package/Identity/Name`, `Package/Identity/Publisher` и имя издателя для поля `PublisherDisplayName`.
3. Соберите автономный EXE из актуального исходного кода. Передайте его и идентичность продукта в сценарий упаковки.

```powershell
./scripts/Build.ps1
./scripts/Build-Msix.ps1 -Executable ./artifacts/publish/win-x64/KnobMixer.exe `
  -PackageName '<Package/Identity/Name>' -Publisher '<Package/Identity/Publisher>' `
  -PublisherDisplayName '<Publisher display name>' -MakeAppx '<путь к MakeAppx.exe>'
```

Файл появится в `artifacts/msix`. MakeAppx входит в Windows SDK и пакет Microsoft.Windows.SDK.BuildTools. Перед отправкой проверьте, что поля идентичности совпадают с Partner Center, а версия оканчивается на `.0`. Проверьте запуск из меню «Пуск», настройку крутилки, выбор аудиосессии, выключение звука, плашку и автозапуск в установленном пакете. Завершите обычную копию KnobMixer перед тестом MSIX, чтобы не дублировать глобальный перехват.

Для карточки приложения используйте описание возможностей из [README](../README.md), скриншоты интерфейса и публичную ссылку на [обработку данных](https://github.com/Sva1pone/KnobMixer/blob/main/docs/privacy.md). В примечании для проверки укажите, что отправка стандартных клавиш громкости воспроизводит работу крутилки. Для проверки медиакоманд нужна настольная Яндекс Музыка с активной аудиосессией.

Запуск EXE с аргументами `--smoke-test <путь-к-отчёту.json> --store-screenshots` сохраняет скриншоты приложения с разрешением 1620 × 1110 для главного окна.

[Упаковка Win32 в MSIX](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-manual-conversion) · [Подготовка к сертификации](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)
