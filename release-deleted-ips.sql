-- PostgreSQL. Run in one session after taking a backup.
-- 1. Read-only preview. Verify the count before proceeding.
SELECT count(*) AS eligible_pairs FROM (
SELECT c."Id" AS client_id, g."Id" AS grey_id, w."Id" AS white_id
FROM "Clients" c
JOIN "GreyAddresses" g ON g."Id" = c."GreyAddressId"
JOIN "WhiteAddresses" w ON w."GrayAddressId" = g."Id"
WHERE c."IsDeleted" IS TRUE
  AND (g."ClientId" IS NULL OR g."ClientId" = c."Id")
  AND NOT EXISTS (
    SELECT 1 FROM "Clients" other
    WHERE other."GreyAddressId" = g."Id" AND other."Id" <> c."Id"
  )
) candidates;

-- 2. Run through the summary. Keep this transaction short: writes are locked.
BEGIN;
SET LOCAL lock_timeout = '5s';
SET LOCAL idle_in_transaction_session_timeout = '90s';
LOCK TABLE "Clients", "GreyAddresses", "WhiteAddresses" IN SHARE ROW EXCLUSIVE MODE;
CREATE TEMP TABLE ip_release ON COMMIT DROP AS
SELECT c."Id" AS client_id, g."Id" AS grey_id, w."Id" AS white_id
FROM "Clients" c
JOIN "GreyAddresses" g ON g."Id" = c."GreyAddressId"
JOIN "WhiteAddresses" w ON w."GrayAddressId" = g."Id"
WHERE c."IsDeleted" IS TRUE
  AND (g."ClientId" IS NULL OR g."ClientId" = c."Id")
  AND NOT EXISTS (
    SELECT 1 FROM "Clients" other
    WHERE other."GreyAddressId" = g."Id" AND other."Id" <> c."Id"
  );

ALTER TABLE ip_release ADD PRIMARY KEY (client_id), ADD UNIQUE (grey_id), ADD UNIQUE (white_id);

UPDATE "WhiteAddresses" w SET "GrayAddressId" = NULL
FROM ip_release r
WHERE w."Id" = r.white_id AND w."GrayAddressId" = r.grey_id;

UPDATE "GreyAddresses" g SET "ClientId" = NULL
FROM ip_release r
WHERE g."Id" = r.grey_id AND g."ClientId" = r.client_id;

UPDATE "Clients" c SET "GreyAddressId" = NULL
FROM ip_release r
WHERE c."Id" = r.client_id AND c."GreyAddressId" = r.grey_id AND c."IsDeleted" IS TRUE;

SELECT count(*) AS selected_pairs,
       count(*) FILTER (WHERE c."GreyAddressId" IS NULL AND w."GrayAddressId" IS NULL
                        AND g."ClientId" IS NULL) AS released_pairs,
       (SELECT count(*) FROM "WhiteAddresses" WHERE "GrayAddressId" IS NULL) AS total_free_white
FROM ip_release r
JOIN "Clients" c ON c."Id" = r.client_id
JOIN "GreyAddresses" g ON g."Id" = r.grey_id
JOIN "WhiteAddresses" w ON w."Id" = r.white_id;

-- 3. In the SAME session choose exactly one command within 90 seconds.
-- COMMIT;
-- ROLLBACK;
