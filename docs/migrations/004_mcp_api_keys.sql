-- Migration 004: mcp_api_keys
-- Faz 3c — MCP server auth için per-user API key
-- Çalıştırmak için: psql -U ranayalcin -d postgres -f 004_mcp_api_keys.sql
--
-- Not:
--  - Key plaintext hiçbir yerde tutulmaz. Sadece BCrypt hash saklanır.
--  - Oluşturulduğu an API bir kez plaintext döner; sonrası kaybolur.
--  - revoked_at NULL = aktif. Logout yerine revoke mantığı.
--  - label: kullanıcının keyi nerede kullandığını hatırlaması için ("Claude Desktop - mac", "cursor" gibi).

CREATE TABLE IF NOT EXISTS mcp_api_keys (
    id            BIGSERIAL   PRIMARY KEY,
    user_id       BIGINT      NOT NULL REFERENCES app_users(id) ON DELETE CASCADE,
    key_hash      VARCHAR(255) NOT NULL,
    label         VARCHAR(100) NOT NULL,
    last_used_at  TIMESTAMPTZ,
    created_date  TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    revoked_at    TIMESTAMPTZ
);

-- Aktif key'leri hızlı bulmak için (auth hot path)
CREATE INDEX IF NOT EXISTS ix_mcp_api_keys_active ON mcp_api_keys(user_id) WHERE revoked_at IS NULL;
CREATE INDEX IF NOT EXISTS ix_mcp_api_keys_user   ON mcp_api_keys(user_id, created_date DESC);
