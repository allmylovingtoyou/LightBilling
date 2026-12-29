# LightBilling на Debian

Хостовый nginx завершает TLS и требует HTTP Basic Auth для сайта и API. Порт 80 обслуживает проверку ACME и перенаправляет на HTTPS. Контейнер web доступен только на loopback. У API и PostgreSQL нет опубликованных портов. Сеть private изолирована. Веб-приложение выполняет только предварительный расчёт правил. Утилиты NAT и шейпера требуют явного router__Enabled=true и в серверный образ не входят.

## Хранение и восстановление

Рабочий каталог root на сервере — /srv/lightbilling. В нём должны оставаться compose.yaml, web.conf, .env, каталог postgres (PostgreSQL 16, uid 70, режим 0700), logs (uid 1654, группа операторов, режим 2750), backups и artifacts (root, 0700). Для .env нужны независимые случайные POSTGRES_PASSWORD и BILLING_PASSWORD в hex, а также ROUTER_ENABLED=false. Права файла 0600. Не заменяйте пароли при восстановлении существующего каталога PostgreSQL.

При потере хранилища Docker восстановите Docker с Compose и выполните от root при сохранных каталогах хоста

```sh
cd /srv/lightbilling
docker load -i artifacts/images.tar.gz
docker compose up -d --wait
docker compose ps
```

Архив содержит postgres:16-alpine, lightbilling-api:net11 и lightbilling-web:modern. Обновляйте его при смене релиза. Убедитесь, что образ Certbot из renew.sh доступен для скачивания или уже загружен. Проверяйте восстановление дампов отдельно. Дамп на том же диске не защищает от потери диска.

## Первичная установка и обслуживание

Файлы http.conf, https.conf и renew.sh содержат маркер PUBLIC_IPV4. Замените его в серверных копиях на публичный IPv4. На хосте нужны nginx, htpasswd, Docker Compose, bzip2 и systemd. Используйте отдельный файл /etc/nginx/billing.htpasswd (root:www-data, 0640). Настройте webroot /var/www/lb-acme и выпустите сертификат до активации https.conf. После настройки проверьте nginx -t и ответы 401 без пароля для / и /api/Network/Preview.

Скрипт restore.sh предназначен только для первичного импорта доверенного старого дампа backups/import.sql.bz2 в новый кластер. Не запускайте его при штатном обновлении. Для обновлений отдельно проверьте миграции и сделайте резервную копию.

Установите файлы lightbilling-*.service и *.timer в /etc/systemd/system и включите таймеры. Проверка состояния и ручной запуск

```sh
systemctl list-timers 'lightbilling*'
systemctl start lightbilling-backup.service
journalctl -u lightbilling-renew.service
tail -F /srv/lightbilling/logs/main$(date +%Y%m%d).txt
```

Для смены пароля выполните от root `htpasswd -B -C 10 /etc/nginx/billing.htpasswd admin`. Храните зашифрованные внешние копии данных и конфигурации отдельно от Git.
