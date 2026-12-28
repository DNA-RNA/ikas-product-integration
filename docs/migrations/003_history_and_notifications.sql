-- Migration 003: product_history + notifications + notification_rules
-- Faz 2 — değişim takibi ve alarm altyapısı
-- Çalıştırmak için: psql -U ranayalcin -d postgres -f 003_history_and_notifications.sql

-- 1. app_users.role: artık 4 değer kabul edilir — 'admin' | 'supplier' | 'merchant' | 'customer'
--    'supplier'  → kendi xml_source'larının sahibi (source_company_id üzerinden filtre)
--    'merchant'  → İkas mağazası sahibi (target_company_id üzerinden filtre)
--    'customer'  → legacy; mevcut kullanıcılar için korundu, yeni açılmayacak
--    Enum constraint koymuyoruz: role'ler app katmanında valide ediliyor, veritabanı esnek kalsın.

-- 2. product_history — SKU bazlı alan değişimlerinin audit log'u
CREATE TABLE IF NOT EXISTS product_history (
    id                           BIGSERIAL PRIMARY KEY,
    product_id                   BIGINT       NOT NULL REFERENCES products(id) ON DELETE CASCADE,
    sku                          VARCHAR(255) NOT NULL,
    xml_source_id                BIGINT       NOT NULL REFERENCES xml_sources(id),
    field_name                   VARCHAR(50)  NOT NULL,
    old_value                    TEXT,
    new_value                    TEXT,
    changed_at                   TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    detected_in_transfer_log_id  BIGINT       REFERENCES transfer_logs(id) ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS ix_product_history_product     ON product_history(product_id, changed_at DESC);
CREATE INDEX IF NOT EXISTS ix_product_history_sku         ON product_history(sku, changed_at DESC);
CREATE INDEX IF NOT EXISTS ix_product_history_changed_at  ON product_history(changed_at DESC);
CREATE INDEX IF NOT EXISTS ix_product_history_xml_source  ON product_history(xml_source_id, changed_at DESC);

-- 3. notification_rules — hangi event tipi, hangi company için, hangi eşikle alarm üretsin
CREATE TABLE IF NOT EXISTS notification_rules (
    id             BIGSERIAL    PRIMARY KEY,
    company_id     BIGINT       REFERENCES companies(id) ON DELETE CASCADE, -- NULL = tüm company'ler (admin kuralı)
    type           VARCHAR(50)  NOT NULL,   -- 'price_change' | 'product_deleted' | 'transfer_failed'
    threshold_json JSONB        NOT NULL DEFAULT '{}'::jsonb,
    enabled        BOOLEAN      NOT NULL DEFAULT TRUE,
    created_date   TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    updated_date   TIMESTAMPTZ
);

CREATE INDEX IF NOT EXISTS ix_notification_rules_company ON notification_rules(company_id) WHERE enabled = TRUE;
CREATE INDEX IF NOT EXISTS ix_notification_rules_type    ON notification_rules(type)       WHERE enabled = TRUE;

-- 4. notifications — kullanıcı-bazlı inbox (per-user)
CREATE TABLE IF NOT EXISTS notifications (
    id            BIGSERIAL    PRIMARY KEY,
    user_id       BIGINT       NOT NULL REFERENCES app_users(id) ON DELETE CASCADE,
    rule_id       BIGINT       REFERENCES notification_rules(id) ON DELETE SET NULL,
    type          VARCHAR(50)  NOT NULL,
    payload_json  JSONB        NOT NULL DEFAULT '{}'::jsonb,
    is_read       BOOLEAN      NOT NULL DEFAULT FALSE,
    created_date  TIMESTAMPTZ  NOT NULL DEFAULT NOW(),
    read_at       TIMESTAMPTZ
);

CREATE INDEX IF NOT EXISTS ix_notifications_user_unread ON notifications(user_id, created_date DESC) WHERE is_read = FALSE;
CREATE INDEX IF NOT EXISTS ix_notifications_user_all    ON notifications(user_id, created_date DESC);

-- 5. Seed: varsayılan alarm kuralları (admin için, tüm company'leri kapsar)
--    Kullanıcılar sonradan kendi company_id ile override edebilir.
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM notification_rules WHERE type = 'price_change' AND company_id IS NULL) THEN
        INSERT INTO notification_rules (company_id, type, threshold_json, enabled) VALUES
            (NULL, 'price_change',    '{"percent": 15}'::jsonb,      TRUE),
            (NULL, 'product_deleted', '{}'::jsonb,                    TRUE),
            (NULL, 'transfer_failed', '{"consecutive": 3}'::jsonb,    TRUE);
    END IF;
END;
$$;
