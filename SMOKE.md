# LightBilling в Docker Desktop

Положите [фронтенд](https://github.com/allmylovingtoyou/FELightBilling/tree/modernization/frontend) из ветки `modernization/frontend` в соседний каталог `../frontend-next`.

В PowerShell из каталога бэкенда запустите `.\Start-Local.ps1`. При первом запуске скрипт создаёт локальный `.env` со случайным паролем. Для существующего тома проекта `lightbilling-smoke` сохраните прежний `POSTGRES_PASSWORD` и задайте `BILLING_DATABASE` с именем уже восстановленной базы. По умолчанию используется `billing`. Дамп автоматически не импортируется.

Compose собирает API и фронтенд, применяет миграции и открывает [локальный сайт](http://127.0.0.1:18080/). API и PostgreSQL доступны только внутри сети Compose. Авторизации нет. Не открывайте порт сайта в интернет.

Остановка с сохранением тома данных

```powershell
docker --context desktop-linux compose stop
```

## Сборка и тесты

Нужны SDK .NET 11 и отдельный сервер PostgreSQL для тестов. Перед запуском тестов задайте переменную окружения `LIGHTBILLING_TEST_DB` со строкой подключения к тестовому серверу. Нужны права создания баз. Без переменной интеграционные тесты пропускаются.

```powershell
dotnet restore LightBilling.sln --locked-mode
dotnet build LightBilling.sln -c Release --no-restore
dotnet test LightBillingTests/LightBillingTests.csproj -c Release --no-build
dotnet package list --vulnerable --include-transitive --no-restore
```

Docker собирает NetworkUtils, но не запускает его. Настройки RouterOS описаны в README.
