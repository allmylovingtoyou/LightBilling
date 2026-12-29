# LightBilling
Very light operators billing 

Простой биллинг, который попросили написать для замены умершего.  
Рассчитан на очень маленьких операторов с ~ 300 абонентами.  
  
Функционал:
1. Клиенты
2. Тарифы
3. Дома.
3. Сетевые параметры 
4. Списание абонентской платы по нажатию кнопки.

Фронтенд [FELightBilling](https://github.com/allmylovingtoyou/FELightBilling/tree/modernization/frontend).

[Локальный запуск .NET 11 и PostgreSQL в Docker](SMOKE.md)

Написано пара тестов для примера) Сроки и бюджет не позволяли сделать полноценное покрытие.

Планы:
1. Переделать генераторы конфигураций для RouterOS.
2. Разнести сущность клиента на более мелкие.




## Local configuration for this source snapshot

Set ConnectionStrings__db for the API and NetworkUtils. Set router__host,
router__username and router__password for RouterOS. NAT also requires NAT_WAN,
NAT_WAN_NEW, NAT_NEW_PREFIXES (comma-separated, no spaces) and NAT_OLD_PREFIX.
Supply the actual site values externally. Network templates use example addresses.
Do not run NAT or shaper against a live router without reviewing the rules.

Integration tests use LIGHTBILLING_TEST_DB to connect to a disposable PostgreSQL server.
Each fixture creates and drops its own randomly named database. The test role needs CREATEDB.
