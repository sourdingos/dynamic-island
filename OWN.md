# Своя сборка Atoll

Основа: [Atoll 2.5.0](https://github.com/Fuwni/dynamic-island-windows) (тег `v2.5.0`, 13.12.2026), лицензия MIT, автор Fuwni.
Файл `LICENSE` не удалять: это единственное условие лицензии.

Версия сборки записана в `DynamicIsland.csproj`: номер оригинала и наш номер через `-own.`, например `2.5.0-own.1`.

## Чем отличается от оригинала

**2.5.0-own.2**

- **Яндекс Музыка во вкладке «Музыка».** Первый источник в списке: сайт music.yandex.ru прямо на острове, со своим входом, поиском и коллекцией. Код: `Services/MusicPlayers.cs`.
- Песня с ♥, которая играла в плеере острова, открывается снова в нём, а не в браузере (для сервисов, которые не дают адрес трека: Яндекс Музыка, Spotify).

**2.5.0-own.1**

- **Итоги дня.** Новая вкладка: время в каждой программе, работа по часам, песни, скриншоты, таймеры, время без уведомлений. Хранится месяц в `%APPDATA%\DynamicIsland\usage.json`, записываются только названия программ и время.
  Код: `MainWindow.Usage.cs`, `Services/DayUsage.cs`, `Services/ForegroundApp.cs`.
- **Напоминания к заметкам.** Колокольчик у каждой заметки. Если в тексте новой заметки есть время, остров сам предлагает напомнить. Нажатие на напоминание открывает заметку.
  Код: `MainWindow.NoteReminders.cs`.
- **Фото отправителя в сообщениях.** Вместо логотипа мессенджера, логотип остаётся маленьким значком. Выключается в настройках.
  Код: `Services/ToastPictures.cs`.
- **Обновления оригинала отключены.** Его установщик поставил бы оригинал поверх нашей версии. Переключатель: `Updater.FromUpstream` в `Services/Updater.cs`.
- **Исправление раскладки выключено по умолчанию.** Эта функция следит за всеми нажатиями клавиш. Включается в настройках.

Проверка этих функций: тесты `tests/DynamicIsland.Tests/OwnFeaturesTests.cs` и запуск отладочной сборки `DynamicIsland.exe --run own <папка для снимков>`.

## Как собрать

GitHub Actions собирает установщик и ZIP после каждого изменения ветки `main` (файл `.github/workflows/build.yml`): вкладка Actions, последний запуск, раздел Artifacts.

На своём компьютере с Windows и .NET 10 SDK:

```
dotnet test tests/DynamicIsland.Tests -c Release
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish/DynamicIsland
```

## Как взять новую версию оригинала

```
git remote add upstream https://github.com/Fuwni/dynamic-island-windows
git fetch upstream --tags
git merge v2.6.0
```

Свежие версии автор помечает тегами, его ветка `main` отстаёт. После слияния проверить, что `Updater.FromUpstream` равен `false`, поменять номер версии и прогнать тесты.
