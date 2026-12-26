# MultiSiteIkas — Mimari ve Yol Haritası

> Son güncelleme: 2026-12-27
> Durum: Faz 1 tamamlandı (XML → İkas senkronu, auth, Hangfire). Bu doküman Faz 2+ planıdır.

---

## 1. Amaç

Tedarikçi (supplier) ile satıcı (merchant) arasındaki **ürün veri senkronizasyonunu** ve bu senkron etrafındaki **gözlemlenebilirliği** tek bir backend üzerinde çözmek.

Tedarikçi ürünlerini XML feed ile yayınlıyor; birden fazla İkas mağazası bu feed'den kendi filtre/fiyat kurallarıyla ürün çekiyor. Problem şu üç boyutta:

1. **Senkronizasyon:** Supplier'ın XML'inde olanlar, merchant'ın İkas mağazasına doğru ve idempotent şekilde aktarılmalı.
2. **Görünürlük:** Supplier "benim ürünlerim hangi merchant'a gitti, nerede hata aldı" sorusunu; merchant "dün neden X SKU transfer olmadı, Y ürünün fiyatı ne zaman değişti" sorusunu cevaplayabilmeli.
3. **Erişim kolaylığı:** Bu sorulara cevap vermek için her kullanıcıyı yeni bir dashboard'a login olmaya zorlamak değer üretmez. Kullanıcı zaten bir LLM asistanı kullanıyorsa (Claude Desktop, Cursor, web.claude.ai, kendi İkas custom app'i), oradan doğrudan sorabilmeli.

**Ürünün farklılaştırıcı değeri:** Veriyi `MCP (Model Context Protocol)` üzerinden role-aware tool'lar olarak sunmak. Dashboard ikincil; MCP birincildir.

---

## 2. Kapsam

### İçinde olanlar

- Supplier XML → PostgreSQL → İkas Admin API (GraphQL) senkronu *(Faz 1 — mevcut)*
- Ürün **değişim geçmişi** (name/price/category/stock diff tracking)
- Rol tabanlı erişim: `admin` / `supplier` / `merchant`
- **MCP server:** role-aware tool'lar (search, history, failed transfers, stats) — stdio + HTTP/SSE
- **RAG** pipeline: canlı ürün özeti + transfer hata log'larının embedding'i, vektör arama
- **Bildirim/alarm** altyapısı: fiyat sapması, silinen ürün, tekrarlayan transfer hatası
- **İnce admin UI** (Next.js): login, kullanıcı/MCP key yönetimi, site mapping/credential config, bildirim inbox, durum sayfası

### Dışında olanlar (bilinçli)

- Kapsamlı ürün tarama/arama arayüzü — MCP üzerinden
- Chat UI (kendi dashboard'umuzda) — kullanıcı kendi LLM client'ında chat yapar
- Analitik dashboard'ları / grafikler — talep oluştuğunda değerlendirilir
- Supplier ↔ merchant doğrudan mesajlaşma / onay akışları — ayrı bir sistem olur
- Multi-tenant SaaS billing, kullanım limiti enforcement
- İkas dışındaki pazaryeri entegrasyonları

### Varsayımlar

- PostgreSQL devam eder; vector store için `pgvector` extension değerlendirilecek (alternatif: Qdrant)
- LLM çağrıları **MCP server'da yapılmaz** — client (Claude Desktop, Next.js API route) yapar
- Embedding sağlayıcı: OpenAI `text-embedding-3-small`
- Chat LLM (Next.js tarafında, opsiyonel ileri faz): Anthropic Claude Haiku 4.5
- Küçük/orta ölçek: tek node, Hangfire SQL Server yerine PostgreSQL storage

---

## 3. Yüksek Seviye Mimari

```
┌─────────────────────────────────────────────────────────────┐
│  Kullanıcıların LLM Client'ları (Claude Desktop/Cursor/...) │
└──────────────────────────┬──────────────────────────────────┘
                           │  MCP (stdio + HTTP/SSE)
                           ▼
┌─────────────────────────────────────────────────────────────┐
│  MultiSiteIkas.McpServer                                    │
│    tools: search_products, get_product_history,             │
│           get_failed_transfers, get_transfer_stats          │
│    auth: X-Api-Key → AppUser → role/company filter          │
└──────────────────────────┬──────────────────────────────────┘
                           │
            ┌──────────────┴──────────────┐
            ▼                             ▼
┌─────────────────────┐        ┌──────────────────────────┐
│ MultiSiteIkas.Rag   │        │ MultiSiteIkas.Data       │
│  embedding, search  │        │  Products, History,      │
│  (pgvector TBD)     │        │  Transfers, Notifications│
└─────────────────────┘        └──────────────────────────┘
                           ▲
                           │
┌──────────────────────────┴──────────────────────────────────┐
│  MultiSiteIkas.API  (ince admin + alarm için)               │
│    /auth, /companies, /site-mappings, /mcp-keys,            │
│    /notifications, /dashboard/status                        │
└──────────────────────────┬──────────────────────────────────┘
                           │
                           ▼
┌─────────────────────────────────────────────────────────────┐
│  dashboard-web/ (Next.js) — İNCE                            │
│    /login, /admin/*, /settings/*, /notifications, /status   │
└─────────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────────┐
│  MultiSiteIkas.Jobs + Worker (Hangfire)                     │
│    XmlPullJob, TransferJob, DiffEventJob,                   │
│    NotificationDispatchJob, EmbedProductSnapshotJob,        │
│    EmbedTransferErrorJob                                    │
└─────────────────────────────────────────────────────────────┘
```

### Solution yapısı (hedef)

```
MultiSiteIkas/
  MultiSiteIkas.Core        (mevcut) — iş kuralları, interface'ler
  MultiSiteIkas.Data        (mevcut) — entity'ler, repository'ler, migration'lar
  MultiSiteIkas.API         (mevcut) — REST API, admin endpoint'leri
  MultiSiteIkas.Jobs        (mevcut) — Hangfire job tanımları
  MultiSiteIkas.Worker      (mevcut) — Hangfire worker host
  MultiSiteIkas.Rag         (YENİ)   — embedding, retrieval, vector store abstraction
  MultiSiteIkas.McpServer   (YENİ)   — MCP host, tool'lar, auth
  MultiSiteIkas.Tests       (mevcut)
  dashboard-web/            (YENİ)   — Next.js, ince admin UI
```

---

## 4. Rol Modeli

Mevcut auth `admin | customer` iki rolünden üçe çıkar:

| Rol | Görünürlük sınırı | Kimlik bağı |
|---|---|---|
| `admin` | Her şey | — |
| `supplier` | Kendi XML kaynağının ürünleri + o ürünlerin gittiği tüm hedef mağazaların transfer durumu | `xml_sources.company_id` |
| `merchant` | Kendi mağazasına gelen ürünler + transfer geçmişi + bildirimler | `companies.id` (target) |

Her repository query'si ve her MCP tool'u bu kimlik bağına göre **sunucu tarafında** filtrelenir. LLM'in yanlışlıkla başka kullanıcının verisini sızdırması mümkün değildir — çünkü veri zaten gelmez.

---

## 5. Veri Modeli Değişiklikleri

### Yeni / değişen tablolar

```
app_users
  + role enum'una 'supplier' ekle

product_history                               (YENİ)
  id, product_id, sku, xml_source_id,
  field_name  ('name'|'category_path'|'sale_price'|'original_price'|'stock_quantity'|'is_deleted'),
  old_value, new_value,
  changed_at, detected_in_transfer_log_id

notifications                                 (YENİ)
  id, user_id, type, payload_json,
  is_read, created_at, read_at

notification_rules                            (YENİ)
  id, company_id, type,
  threshold_json, enabled, created_at

mcp_api_keys                                  (YENİ)
  id, user_id, key_hash, label,
  last_used_at, created_at, revoked_at

rag_chunks                                    (YENİ — Faz 3)
  id, source_type ('product_snapshot'|'transfer_error'),
  source_id, content, embedding VECTOR(1536),
  metadata JSONB (company_id, sku, ...),
  created_at, updated_at
```

### Migration notu

`pgvector` extension Faz 3a'da enable edilir. `product_history` ve `notifications` tabloları Faz 2'de migration ile gelir.

---

## 6. MCP Server Tasarımı

### Transport
- **stdio:** Claude Desktop'tan local bağlanma — Faz 3c MVP
- **HTTP+SSE:** Next.js ve diğer uzak client'lar — stdio bittikten sonra

### Auth
```
Client config'inde env: { "MCP_API_KEY": "sk_mcp_..." }
→ ApiKeyAuthenticator header'dan okur
→ mcp_api_keys.key_hash ile eşle
→ user_id, role, company_id → IUserContext
→ tool'lar bu context ile repository'leri çağırır
```

### MVP tool'ları

| Tool | Parametre | Kaynak |
|---|---|---|
| `search_products` | `query`, `limit=10`, `company_id?` | Faz 3c: Postgres trigram. Faz 3a sonrası: pgvector |
| `get_product_history` | `sku`, `days=30` | `product_history` |
| `get_failed_transfers` | `since?`, `sku?` | `product_transfers` + `transfer_logs` |
| `get_transfer_stats` | `period`, `company_id?` | özet sorgu |

### Resource'lar (statik okuma)
- `ikas://product/{sku}` → ürün detay JSON
- `ikas://company/{id}/summary` → özet metin

---

## 7. RAG Pipeline

**İçerik kaynağı:** canlı ürün snapshot'ı + transfer hata log'ları. (İkas statik dokümantasyonu şimdilik kapsam dışı.)

**Akış:**
1. `EmbedProductSnapshotJob` — XML pull sonrası değişen SKU'lar için snapshot metni üretir ("SKU X, isim Y, kategori Z, fiyat T; son 7 günde fiyat 2 kez değişti"), OpenAI ile embed'ler, `rag_chunks`'a upsert eder.
2. `EmbedTransferErrorJob` — her transfer job sonunda `status=failed` olanları embed'ler.
3. `RagCleanupJob` — haftalık, silinmiş/eski snapshot chunk'larını temizler.

**Retrieval:** sorguyu embed et → top-K cosine similarity → metadata filter (`company_id`, `source_type`) → sonucu MCP tool response'u olarak dön. LLM çağrısı MCP'de yoktur; sonucu client'ın LLM'i yorumlar.

---

## 8. Bildirim / Alarm Altyapısı

**Trigger'lar (Faz 2b):**
- Fiyat değişimi > %X (merchant konfigüre eder, varsayılan %15)
- Ürün silindi (XML'den düştü)
- Transfer N kez üst üste başarısız (varsayılan N=3)

**Pattern:** XML diff servisi bir `IDomainEventPublisher` üzerinden in-process event yayınlar; `NotificationRuleEngine` event'i tüketir, eşleşen `notification_rules` için `notifications` tablosuna kayıt yazar.

**Delivery:**
- Önce **in-app inbox** (dashboard'daki `/notifications`)
- Sonra opsiyonel **email** (SendGrid veya SMTP) — kullanıcı per-rule açar

---

## 9. Faz Sırası ve Adımlar

Fazlar ardışık ama bazı adımlar iç içe çalışır (özellikle 2a + 2b event publisher'da buluştuğu için).

### Faz 2 — Değişim takibi + rol + bildirim (iç içe)

1. `AppUser.Role` enum'una `supplier` ekle; `[Authorize]` policy'leri güncelle.
2. Migration: `product_history`, `notifications`, `notification_rules`.
3. `IProductDiffService` — XML pull'da upsert öncesi eski/yeni değer karşılaştırması.
4. `IDomainEventPublisher` (basit in-process) + event tipleri: `ProductChanged`, `ProductDeleted`, `TransferFailed`.
5. XML pull job'una diff adımı: history yaz + event yayınla.
6. `NotificationRuleEngine` — event tüketir, rule eşleştirir, notification üretir.
7. `GET /api/products/:sku/history` endpoint.
8. `GET/POST /api/notification-rules`, `GET /api/notifications`, `PATCH /api/notifications/:id/read` endpoint'leri.
9. Dashboard query'lerini `supplier` rolüne göre genişlet.

### Faz 3c — MCP Server

1. `MultiSiteIkas.McpServer` projesini sln'e ekle, `ModelContextProtocol` NuGet.
2. Boş stdio host + `ping` tool → Claude Desktop'tan bağlanıp doğrula.
3. Migration: `mcp_api_keys` tablosu. Admin endpoint: key create/list/revoke.
4. `ApiKeyAuthenticator` + `IUserContext` scoped service.
5. `search_products` tool — trigram search ile MVP.
6. `get_product_history` tool.
7. `get_failed_transfers` tool.
8. `get_transfer_stats` tool.
9. HTTP+SSE transport'u aynı tool'larla aç.
10. `claude_desktop_config.example.json` repo'ya ekle, README güncelle.

### Faz 3a + 3b — Rag kütüphanesi ve embedding job'ları

1. `pgvector` vs Qdrant karar: küçük POC, sorgu latency ölç.
2. `pgvector` extension enable, `rag_chunks` migration.
3. `MultiSiteIkas.Rag` projesi: `IEmbeddingClient` (OpenAI), `IVectorStore`, `IRagService`.
4. `EmbedProductSnapshotJob` + `EmbedTransferErrorJob` Hangfire tanımla.
5. MCP'deki `search_products` tool'unu trigram'dan vector'e geçir.
6. İsteğe bağlı: MCP'ye `ask_product_change(sku, question)` tool'u — snapshot + history retrieval dönderir.

### Faz 2c — İnce Next.js UI

1. `dashboard-web/` iskelesi, auth (JWT fetch), protected routes.
2. `/admin/users`, `/admin/mcp-keys`, `/admin/companies` ekranları.
3. `/settings/site-mappings`, `/settings/notification-rules`.
4. `/notifications` inbox, `/status` son 24 saat özeti.
5. Opsiyonel: İkas custom app paketlemesi değerlendirme.

### Faz 4 — Opsiyonel/ileri

- İkas custom app (merchant deneyimini İkas admin içinde gömmek).
- Email delivery (SendGrid).
- Observability: OpenTelemetry + log aggregation.
- Chat UI (Next.js) — gerçek talep oluşursa.

---

## 10. Kararlar ve Açık Noktalar

### Kararlar
- Frontend: Next.js, ama **ince** — chat ve veri tarama UI'ı değil.
- LLM: Anthropic Claude Haiku 4.5 (chat), OpenAI (embedding).
- MCP birincil arayüz; UI ikincil.
- Supplier ↔ merchant iletişim: dolaylı (veri senkronu) + alarm/bildirim.
- MCP transport: önce stdio, sonra HTTP/SSE.

### Açık
- Vector store: pgvector mi Qdrant mı — Faz 3a başında POC ile karar.
- Email delivery sağlayıcısı — Faz 2c'de netleşir.
- İkas custom app yolu — Faz 4'te araştırılır.

---

## 11. Config / Secret

```
# appsettings (hassas olanlar user-secrets veya env ile)
Jwt:Key, Jwt:Issuer, Jwt:Audience
Postgres:ConnectionString
Hangfire:ConnectionString
Ikas:Base: https://api.myikas.com/api/v2/admin/graphql
OpenAI:ApiKey                    # embedding
OpenAI:EmbeddingModel = text-embedding-3-small
Anthropic:ApiKey                 # Faz 2c chat (opsiyonel)
Rag:VectorStore = pgvector|qdrant
Rag:TopK = 6
Mcp:Transport = stdio|http|both
```

MCP client'larına verilen `sk_mcp_...` key'leri `mcp_api_keys.key_hash` olarak **sadece hash** halinde saklanır; oluşturma anında kullanıcıya bir kez gösterilir.
