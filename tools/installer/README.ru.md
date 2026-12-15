# Автономный установщик Windows

[English](README.md) · **Русский**

Из корня репозитория нужны Python 3.12+, .NET SDK 10 и проверенный ZIP для Windows. Положи оригинальный пакет NuGet Microsoft.NETFramework.ReferenceAssemblies.net48 1.0.3 в `.cache/net48-refs.zip`. Подготовь [файлы с указанными SHA-256](dependencies.sha256). Установщик и сборщик работают без скачиваний.

- `bepwin.zip` — оригинальный [BepInEx 5.4.23.3 x86](https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x86_5.4.23.3.zip). `beplicense` и `bepreadme.md` — лицензия и README проекта.
- `Doorstop-source.zip` содержит [исходники UnityDoorstop 4.4.0](https://github.com/NeighTools/UnityDoorstop/archive/851712bfef21c90e01c951e024609e76716d55f9.zip) для неизменённого winhttp.dll под LGPL. Добавь его лицензию и лицензии BepHarmony, Harmony, HarmonyX, MonoMod и Cecil. Точные версии файлов указаны в [списке исходных ревизий](source-lock.json). Храни кеш вне Git.

[Собрать всё одной командой](../../docs/ru/RELEASE.md). Если уже есть обычный Windows ZIP, для повторной упаковки укажи пустой выходной каталог.

```sh
python3 tools/installer/build.py builds/release/KeeperAssistant-0.5.0-Windows.zip --deps .cache/installer --output review/windows --legacy previous.zip
```

Опусти `--legacy`, если нет старого ZIP с двумя DLL. Сборщик выдаёт автономный Setup EXE, Manual ZIP, Vortex TEST ZIP и Third-Party Sources ZIP с SHA-256. Внутри EXE лежат отдельные файлы BepInEx и мода. «Лицензии» или `--licenses` показывают инструкции и уведомления без интернета. Сборщик читает ресурсы EXE без его запуска, сверяет хеши и тестирует операции на временных папках в .NET 10. У неподписанного WinForms EXE проверь интерфейс на Windows с .NET Framework 4.8 и включённой защитой.

Выдавай исходный архив UnityDoorstop 4.4.0 без изменений под именем Third-Party Sources. По [§ 4 LGPL 2.1](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html#section4) при скачивании обеспечь равный доступ к исходникам с той же страницы, что и к EXE. Сохраняй эту пару для каждой доступной версии и на зеркалах. Для прямой передачи приложи оба файла.

Установщик работает с правами текущего пользователя. Проверяет локальную игру x86 и добавляет BepInEx только при чистой установке. Останавливается при конфликте загрузчиков, дубликатах плагина, ссылках, известных метках Vortex и посторонних файлах по целевым путям. Закрой игру и проверь выбранную папку. Используй один способ установки. Одна предыдущая версия хранится в `BepInEx/KeeperAssistant/setup`. Для отката старого формата нужны сохранённые runtime и указатель. Для восстановления пропавшего плагина запусти установщик той же версии. Неопознанную DLL сохрани отдельно и вынеси из plugins.

Автооткат срабатывает на перехваченных ошибках ввода-вывода. После потери питания сохрани папку `.keeper-setup-*`, проверь файлы и верни внешнюю копию до запуска игры. Сейвы, переводы и настройки копируй отдельно. Перед заявлением поддержки проверь окно установщика на Windows, запуск из Steam и установку, обновление, отключение и удаление в Vortex.

## Проверка без игры

Нужны Python 3.12+, закреплённый .NET SDK и Node.js. Первая команда загружает только публичные зависимости установщика и сверяет SHA-256. Вторая работает офлайн с этим кешем.

```sh
python3 tools/installer/inputs.py --deps .cache/ci-setup/deps --net48 .cache/ci-setup/net48.nupkg --vortex-extension .cache/ci-setup/vortex.js
python3 tools/installer/smoke.py --deps .cache/ci-setup/deps --net48 .cache/ci-setup/net48.nupkg --vortex-extension .cache/ci-setup/vortex.js
```

[Переносимые проверки](../../.github/workflows/check.yml) выполняют обе команды на раннерах GitHub для Windows, macOS и Linux. Прогон дважды собирает Setup, Manual ZIP и Vortex TEST ZIP с синтетической DLL, сравнивает хеши и проверяет операции установщика на временных папках. Он проверяет функции установки расширения Vortex 1.2.1. На Windows прогон дополнительно вызывает установку и удаление из собранного Setup под .NET Framework. Запуск игры, интерфейс установщика и развёртывание в клиенте Vortex проверяются отдельно перед выпуском.
