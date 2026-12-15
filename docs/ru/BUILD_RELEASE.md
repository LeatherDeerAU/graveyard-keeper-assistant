# Воспроизводимые выпуски

[English](../BUILD_RELEASE.md) · **Русский**

Команды выполняются из корня checkout на теге. Теги выпусков имеют вид `vX.Y.Z-rc.N` и `vX.Y.Z`. Оба варианта собираются из фиксированного коммита в `main` на SDK, закреплённом в [global.json](../../global.json). Числовая часть тега должна совпадать с `KeeperLoader.ReleaseVersion`. В [режиме разработки](BUILD.md) по-прежнему работают отдельный runtime и F9.

## Подготовь закрытый набор ссылочных сборок

На целевой платформе используй лицензионную Steam 1.407 с BepInEx 5.4.23.3. Для macOS нужна x64, для Windows x86. Скачай [Refasmer CLI 2.0.3 с NuGet](https://www.nuget.org/packages/JetBrains.Refasmer.CliTool/2.0.3). Генератор сверяет SHA-256 исходного NuGet-пакета. Задай папку игры через `KEEPER_GAME_ROOT` и выбери новый каталог внутри `.cache`.

```sh
python3 scripts/reference_kit.py --game "$KEEPER_GAME_ROOT" --target macOS \
  --refasmer .cache/tools/refasmer.nupkg --output .cache/kits/macos
```

На Windows используй PowerShell, `py -3`, `--game "$env:KEEPER_GAME_ROOT"` и `--target Windows`. Все входы в наборе генерируются из одной установки. Refasmer сохраняет метаданные `mscorlib` целиком для Roslyn, а в остальных DLL оставляет публичный API и необходимые для компиляции метаданные. Реализации методов исключаются. Храни набор, извлечённые метаданные и оригинальные библиотеки на авторизованных машинах с ограниченным доступом, вне Git, артефактов CI и релизов. Чистая машина может собрать мод офлайн с этим набором и закреплённым SDK. Для такой сборки всё равно нужен набор, подготовленный из лицензионной установки.

## Собери и сравни две копии

```sh
python3 scripts/keeper.py package --tag v0.5.0 --target macOS \
  --references .cache/kits/macos --compare-game "$KEEPER_GAME_ROOT" \
  --output builds/candidate-macos
```

```powershell
py -3 scripts/keeper.py package --tag v0.5.0 --target Windows `
  --references .cache/kits/windows --compare-game "$env:KEEPER_GAME_ROOT" `
  --installer-deps .cache/installer --net48 .cache/net48-refs.zip `
  --output builds/candidate-windows
```

Для Windows подготовь [закреплённые зависимости установщика](../../tools/installer/README.ru.md). На чистой машине опусти `--compare-game`. До создания черновика сравни пакет с результатом компиляции на установленных DLL на каждой целевой платформе. Сравнение охватывает весь плагин со встроенным runtime. Каждый запуск собирает два независимых дерева исходников, нормализует время записей и порядок файлов в ZIP и сверяет хеши всех файлов, включая неподписанный EXE. Результат включает сведения о сборке и отдельные SHA-256. `--previous` проверяет обновление и откат ручной установки. `--legacy` дополнительно проверяет миграцию в Setup с реального ZIP с двумя DLL. `--windows-trial` берёт набор macOS для локальной проверки файлов Windows и маркирует их `UNVERIFIED`.

[Переносимые проверки GitHub](../../.github/workflows/check.yml) запускают тесты и [две независимые сборки установщика на фикстуре](../../tools/installer/README.ru.md#проверка-без-игры) на Windows, macOS и Linux с токеном на чтение. [Ручная сборка кандидата](../../.github/workflows/candidate.yml) использует тот же тег на выделенных раннерах Windows и macOS. Нужны Python 3.12+, окружение `keeper-release` и локальные переменные раннеров `KEEPER_RELEASE_REFERENCES`, `KEEPER_GAME_ROOT`, а для Windows также `KEEPER_INSTALLER_DEPS` и `KEEPER_NET48`. Предыдущие архивы можно задать через `KEEPER_PREVIOUS_PACKAGE` и `KEEPER_LEGACY_PACKAGE`. Запускай workflow на теге только после разрешения загрузить файлы кандидата в приватный репозиторий. Для опциональной аттестации репозиторий должен поддерживать GitHub Artifact Attestations.

## Проверь игру и подготовь черновик

Пройди [проверки игры и установки](RELEASE.md) на копиях сохранений. На macOS используй только тихую фоновую песочницу. Собери отдельные ZIP диагностики после запуска macOS, запуска Windows после Setup и запуска после развёртывания Vortex. Должны совпасть хеши пакета и точный Git SHA. Оставь диагностические ZIP локально.

Сохрани результаты проверки Windows и Vortex в локальном JSON с ключами `windows` и `vortex`. Для каждого укажи SHA-256 в `artifactSha256`, ОС и версии инструментов в `environment` и массив `passed` с названиями из таблицы. Для Windows укажи хеш проверенного Setup EXE, для Vortex хеш проверенного ZIP.

| Ключ | Проверки |
|---|---|
| `windows` | `install`, `existing-bepinex`, `migration`, `update`, `rollback`, `remove`, `saves`, `launch` |
| `vortex` | `deploy`, `launch`, `update`, `disable`, `purge`, `saves` |

```sh
python3 scripts/distribute.py --tag v0.5.0 \
  --macos builds/candidate-macos --windows builds/candidate-windows \
  --macos-report review/macos.zip --windows-report review/windows.zip --vortex-report review/vortex.zip \
  --lifecycle review/lifecycle.json --notes review/notes.md \
  --installer-deps .cache/installer --output builds/distribution
```

Подготовь заметки к выпуску на двух языках. До подготовки черновика запусти `python3 scripts/upstream_sources.py .cache/installer/sources` или скопируй уже проверенные архивы в кеш установщика на координаторе. BepInEx, BepInEx.Harmony, HarmonyX, MonoMod, MonoMod.Common, Mono.Cecil и UnityDoorstop закреплены по коммиту и SHA-256. В комплект входит ZIP исходников с манифестом. Предварительно собранные тестовые фикстуры, перечисленные в манифесте, исключены. Оригинальный ZIP с исходниками UnityDoorstop остаётся рядом с Setup. Команда также формирует SHA256SUMS, сведения о сборке и SBOM в формате CycloneDX. Координатор сверяет все ресурсы внутри Setup с закреплёнными входами без запуска установщика. SBOM перечисляет эти файлы, включая нативный UnityDoorstop `winhttp.dll`. В папке Nexus лежат те же проверенные байты и статичная галерея из тега. После проверки из имени Vortex удаляется `TEST`. Для создания Draft Release повтори команду с новым выходным каталогом, флагом `--create-draft` и авторизованным GitHub CLI. Команда проверяет удалённый тег и его принадлежность к GitHub `main`, а также сообщает статус Immutable Releases, если его отдаёт API. Для RC устанавливается признак prerelease. Если загрузка прервалась, повтори запуск workflow. Он сверит заголовок, заметки и хеши уже загруженных файлов, затем добавит недостающие файлы в тот же черновик.

Если workflow аттестовал файлы, добавь `--attested`. Перед созданием черновика команда проверит аттестации каждого платформенного файла по репозиторию, workflow и коммиту. Настройки репозитория и публикация остаются отдельными действиями владельца. Сверь скачанные из черновика файлы с SHA256SUMS. Immutable Releases действует после публикации, когда репозиторий поддерживает эту функцию и она включена.

Черновик можно создать кнопкой **Run workflow** на теге в [Prepare GitHub draft and Nexus handoff](../../.github/workflows/draft.yml). Выделенному координатору нужны Python, GitHub CLI, закреплённый .NET SDK, окружение `keeper-release-draft` и локальные входы из workflow. Перед запуском положи на координатор проверенные файлы и доказательства. Комплект Nexus останется на координаторе, а workflow создаст черновик на GitHub.

## Authenticode

Подпиши копию воспроизводимого Setup на Windows согласованным сертификатом. Используй SHA-256 для подписи и доверенную метку времени RFC 3161.

```powershell
signtool sign /sha1 $CertificateStoreThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $SignedSetup
signtool verify /pa /all /tw /v $SignedSetup
```

Оставь исходный неподписанный файл в каталоге Windows-сборки. Экспортируй публичный сертификат подписанта как DER-файл `.cer` и получи его SHA-256 командой `Get-FileHash -Algorithm SHA256 $SignerCertificate`. Проверь установку подписанного Setup и укажи хеш именно этого файла в записи проверок Windows.

Чтобы включить подписанный Setup в комплект, передай `--signed-setup <signed.exe> --signer-sha256 <certificate-sha256>` на координаторе Windows. Если SignTool находится вне PATH, добавь `--signtool <путь>`. Утилита проверяет подписанта, метку RFC 3161 и доверие Windows, затем сверяет EXE с воспроизводимым файлом. Допустимы только изменения полей Authenticode и добавленная подпись. GitHub и Nexus получают один и тот же подписанный файл. Запись выпуска содержит оба хеша Setup и отпечатки сертификатов подписанта и службы времени. Аттестация сборки GitHub по-прежнему относится к воспроизводимому неподписанному входу.

Для workflow черновика задай локальные переменные координатора `KEEPER_SIGNED_SETUP`, `KEEPER_SETUP_SIGNER_SHA256` и при необходимости `KEEPER_SIGNTOOL`. Workflow проверяет уже подписанный файл. Подпись выполняется на отдельном Windows-хосте, приватный ключ остаётся там.
