# Локальный API Corvax Vanilla

Адаптирован из GoobStation-Events для клиентской проверки Tales. Игровые исходники
не менялись: подключение — Directory.Build.targets, API — только в этой папке.
Нужны SS14_AUTOMATION_PORT=12215, сервер 127.0.0.1:12215 и подключённый к нему
клиент. Без переменной API выключен. Именованные каналы доступны текущему
пользователю Windows. После изменения API собрать Content.Client и Content.Server.

Вызов: Invoke-LocalAutomation.ps1 -Port 12215 -Request @{op='status'}.
Операции: status, capabilities, entity, entities, nearby, prototypes, commands,
console, read/write/list/invoke. Клиент: bindings, input, key, pointer, ui, click,
focus, setText. Сервер: spawn, delete, teleport, join. Для VV берите локальный uid
соответствующей стороны из entity; сетевые ID могут отличаться от него.

loadPrototypes принимает yaml и вызывает штатный IGamePrototypeLoadManager,
используемый loadprototype. Dispatched не означает успешной валидации:
проверяйте server adminbus и фактические прототипы клиента. Ресурсы и FTL сначала
загружаются console uploadfolder Tales. Не обходить строгую валидацию.

Еда Vanilla: один ActivateItemInHand запускает повторение укусов; второй может
отменить do-after. Ближний бой: pointer на цель и Use down несколько кадров,
затем Use up без target entity — цель уже может быть уничтожена.
Для скриншота используйте key F2, а не сетевой input TakeScreenshot.
PNG: bin/Content.Client/user_data/Screenshots.

Сценарии и доказательства: events/chernobyl-prototype-repair/ (во внешнем рабочем каталоге).
Start-ClientCheck.ps1 запускает сервер, -Client запускает клиент.
Test-TalesClient.ps1 повторяет проверку еды и упаковки через обычный ввод.

`Get-LocalAutomationLog.ps1` сохранён как исторический помощник проверки Tales: ему нужен внешний каталог `events/chernobyl-prototype-repair` рядом с репозиторием. Этот каталог не включён в набор; в чистом клоне используй обычные журналы клиента/сервера напрямую.
