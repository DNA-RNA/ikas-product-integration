# MultiSiteIkas — Mimari ve Yol Haritası

> Son güncelleme: 2026-12-28
> Durum: **Faz 1 ✓**, **Faz 2 ✓** (değişim takibi + roller + bildirim), **Faz 3c (MCP) iskeleti ✓** (stdio + 5 tool + key yönetimi). Sıradaki: Faz 3a (RAG) + HTTP transport.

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
- Ürün **değişim geçmişi** (name/price/category/stock diff tracking) *(Faz 2 — mevcut)*
- Rol tabanlı erişim: `admin` / `supplier` / `merchant` *(Faz 2 — mevcut)*
- **Bildirim/alarm** altyapısı: fiyat sapması, silinen ürün, tekrarlayan transfer hatası *(Faz 2 — mevcut)*
- **MCP server:** role-aware tool'lar (search, history, failed transfers, stats) — stdio + HTTP/SSE *(Faz 3c — sıradaki)*
- **RAG** pipeline: canlı ürün özeti + transfer hata log'larının embedding'i, vektör arama *(Faz 3a/3b)*
- **İnce admin UI** (Next.js): login, kullanıcı/MCP key yönetimi, site mapping/credential config, bildirim inbox, durum sayfası *(Faz 2c)*

### Dışında olanlar (bilinçli)

- Kapsamlı ürün tarama/arama arayüzü — MCP üzerinden
- Chat UI (kendi dashboard'umuzda) — kullanıcı kendi LLM client'ında chat yapar
- Analitik dashboard'ları / grafikler — talep oluştuğunda değerlendirilir
- Supplier ↔ merchant doğrudan mesajlaşma / onay akışları — ayrı bir sistem olur
- Multi-tenant SaaS billing, kullanım limiti enforcement
- İkas dışındaki pazaryeri entegrasyonları

### Varsayımlar

- PostgreSQL devam eder; vector store için `pgvector` extension kullanılacak (ayrı servis yok)
- LLM çağrıları **MCP server'da yapılmaz** — client (Claude Desktop, Next.js API route) yapar
- Embedding sağlayıcı: OpenAI `text-embedding-3-small` (1536 dim)
- Chat LLM (Next.js tarafında, opsiyonel ileri faz): Anthropic Claude Haiku 4.5
- Küçük/orta ölçek: tek node, Hangfire PostgreSQL storage

---

## 3. Yüksek Seviye Mimari

```
┌─────────────────────────────────────────────────────────────┐
│  Kullanıcıların LLM Client'ları (Claude Desktop/Cursor/...) │
└──────────────────────────┬──────────────────────────────────┘
                           │  MCP (stdio + HTTP/SSE)
                           ▼
┌─────────────────────────────────────────────────────────────┐
│  MultiSiteIkas.McpServer                        (Faz 3c)    │
│    tools: search_products, get_product_history,             │
│           get_failed_transfers, get_transfer_stats          │
│    auth: X-Api-Key → AppUser → role/company filter          │
└──────────────────────────┬──────────────────────────────────┘
                           │
            ┌──────────────┴──────────────┐
            ▼                             ▼
┌─────────────────────┐        ┌──────────────────────────┐
│ MultiSiteIkas.Rag   │        │ MultiSiteIkas.Data       │
│  OpenAI embedding,  │        │  Products, History,      │
│  pgvector store,    │        │  Transfers, Notifications│
│  retrieval (Faz 3a) │        │  (Faz 2 — mevcut)        │
└─────────────────────┘        └──────────────────────────┘
                           ▲
                           │
┌──────────────────────────┴──────────────────────────────────┐
│  MultiSiteIkas.API  (ince admin + alarm için)   (mevcut)    │
│    /auth, /companies, /site-mappings, /mcp-keys (Faz 3c),   │
│    /notifications (Faz 2 ✓), /products/sku/*/history ✓,     │
│    /dashboard/status                                        │
└──────────────────────────┬──────────────────────────────────┘
                           │
                           ▼
┌─────────────────────────────────────────────────────────────┐
│  dashboard-web/ (Next.js) — İNCE                (Faz 2c)    │
│    /login, /admin/*, /settings/*, /notifications, /status   │
└─────────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────────┐
│  MultiSiteIkas.Jobs + Worker (Hangfire)                     │
│    XmlPullJob (diff dahil ✓), TransferJob,                  │
│    OrchestratorJob, (planned) EmbedProductSnapshotJob,      │
│    EmbedTransferErrorJob                                    │
└─────────────────────────────────────────────────────────────┘
```

### Solution yapısı (hedef)

```
MultiSiteIkas/
  MultiSiteIkas.Core        (mevcut) — iş kuralları, interface'ler
    Events/                 (Faz 2 ✓) — domain events + in-process publisher
    Services/               (Faz 2 ✓) — ProductDiffService, NotificationHandler
  MultiSiteIkas.Data        (mevcut) — entity'ler, repository'ler, migration'lar
  MultiSiteIkas.API         (mevcut) — REST API, admin endpoint'leri
  MultiSiteIkas.Jobs        (mevcut) — Hangfire job tanımları
  MultiSiteIkas.Worker      (mevcut) — Hangfire worker host
  MultiSiteIkas.Rag         (YENİ — Faz 3a) — OpenAI embedding, pgvector store, retrieval
  MultiSiteIkas.McpServer   (YENİ — Faz 3c) — MCP host, tool'lar, auth
  MultiSiteIkas.Tests       (mevcut)
  dashboard-web/            (YENİ — Faz 2c) — Next.js, ince admin UI
```

---

## 4. Rol Modeli *(Faz 2 ✓ uygulandı)*

| Rol | Görünürlük sınırı | Kimlik bağı | Not |
|---|---|---|---|
| `admin` | Her şey | — | Her event'te notification alır |
| `supplier` | Kendi XML kaynağının ürünleri + o ürünlerin gittiği tüm hedef mağazaların transfer durumu | `xml_sources.source_company_id` | Faz 2'de eklendi |
| `merchant` | Kendi mağazasına gelen ürünler + transfer geçmişi + bildirimler | `companies.id` (target) | Faz 2'de eklendi |
| `customer` | *(legacy)* mevcut kullanıcılar için korundu | — | Yeni kullanıcı aç**ma**; geriye uyumluluk |

**Enforcement noktaları:**
- `AuthController.CreateUser` — 4 rolü kabul eder.
- `DashboardController.GetStats` — admin / supplier / merchant için ayrı SQL path'leri.
- `NotificationHandler.ResolveTargetsForSourceAsync` — event hedef kitlesini role göre filtreler.
- `ProductsController` → `GET /sku/{sku}/history` — supplier sadece kendi company'sinin SKU'larını görür.

Her repository query'si ve her MCP tool'u (Faz 3c'de) bu kimlik bağına göre **sunucu tarafında** filtrelenir. LLM'in yanlışlıkla başka kullanıcının verisini sızdırması mümkün değildir — çünkü veri zaten gelmez.

---

## 5. Veri Modeli

### Faz 2'de eklendi *(migration: `003_history_and_notifications.sql`)*

```sql
product_history
  id, product_id, sku, xml_source_id,
  field_name  ('name'|'category_path'|'sale_price'|'original_price'|'stock_quantity'|'is_deleted'),
  old_value, new_value,
  changed_at, detected_in_transfer_log_id

notification_rules
  id, company_id (NULL = global),
  type ('price_change'|'product_deleted'|'transfer_failed'),
  threshold_json JSONB,
  enabled, created_date, updated_date

notifications
  id, user_id, rule_id, type,
  payload_json JSONB, is_read,
  created_date, read_at
```

**Seed:** 3 varsayılan global kural — `price_change` (%15 eşik), `product_deleted` (her zaman), `transfer_failed` (3 ardışık hata).

### Faz 3a'da eklenecek

```sql
-- pgvector extension
CREATE EXTENSION IF NOT EXISTS vector;

rag_chunks
  id, source_type ('product_snapshot'|'transfer_error'),
  source_id (nullable),
  content TEXT,
  embedding VECTOR(1536),
  metadata JSONB (company_id, sku, xml_source_id, ...),
  created_at, updated_at

-- HNSW index
CREATE INDEX ON rag_chunks USING hnsw (embedding vector_cosine_ops);
```

### Faz 3c'de eklenecek

```sql
mcp_api_keys
  id, user_id, key_hash, label,
  last_used_at, created_date, revoked_at
```

---

## 6. MCP Server Tasarımı *(Faz 3c — sıradaki)*

### Framework / NuGet

- **`ModelContextProtocol`** — resmi .NET SDK. stdio + HTTP transport, tool/resource API'si. Server kendisi **LLM çağırmaz** — sadece tool execute edip sonuç döner.

### Transport
- **stdio:** Claude Desktop'tan local bağlanma — MVP
- **HTTP+SSE:** Next.js ve diğer uzak client'lar — stdio sonrası

### Auth
```
Client config'inde env: { "MCP_API_KEY": "sk_mcp_..." }
→ ApiKeyAuthenticator header'dan okur
→ mcp_api_keys.key_hash ile eşle (BCrypt)
→ user_id, role, company_id → IUserContext (scoped)
→ tool'lar bu context ile repository'leri çağırır
```

### MVP tool'ları

| Tool | Parametre | Kaynak |
|---|---|---|
| `search_products` | `query`, `limit=10`, `company_id?` | İlk sürüm: Postgres trigram. Faz 3a sonrası: pgvector |
| `get_product_history` | `sku`, `days=30` | `product_history` (Faz 2 ✓) |
| `get_failed_transfers` | `since?`, `sku?` | `product_transfers` + `transfer_logs` |
| `get_transfer_stats` | `period`, `company_id?` | özet sorgu |

### Resource'lar (statik okuma)
- `ikas://product/{sku}` → ürün detay JSON
- `ikas://company/{id}/summary` → özet metin

---

## 7. RAG Pipeline *(Faz 3a + 3b — sıradaki fazda)*

**İçerik kaynağı:** canlı ürün snapshot'ı + transfer hata log'ları. (İkas statik dokümantasyonu şimdilik kapsam dışı.)

### Framework seçimi: Thin custom

Microsoft.SemanticKernel ve Kernel Memory alternatifleri değerlendirildi; **thin custom tercih edildi.**

**Neden thin custom:**
- MCP server LLM'i çalıştırmıyor — SK/Kernel Memory'nin asıl değeri olan planner/agent katmanı burada havada kalıyor.
- Öğrenme hedefi: embedding, chunking, cosine similarity gibi temel kavramlar doğrudan kodda görünür olsun.
- Daha az bağımlılık + daha az breaking change riski.
- Gerçekten ihtiyaç olursa üstüne SK eklemek 1 saatlik iş.

### Stack

| Bileşen | NuGet / Teknoloji | Rolü |
|---|---|---|
| Embedding model | OpenAI `text-embedding-3-small` (1536 dim) | Metin → vektör |
| Embedding client | `OpenAI` (resmi .NET SDK) | API çağrısı |
| Vector store | PostgreSQL + `pgvector` extension | ANN search (HNSW index) |
| Vector tip entegrasyonu | `Pgvector` NuGet | Npgsql ↔ `vector` kolonu |
| Chunking/formatting | Kendi `*Builder` sınıflarımız | Product+history / transfer error → metin |
| Retrieval orkestrasyonu | Kendi `IRagService` | query → embed → search → filter |
| Chat LLM (opsiyonel, Next.js tarafında) | Anthropic Claude Haiku 4.5 | Yalnızca Next.js chat UI için (Faz 3e, opsiyonel) |

### Proje iskeleti

```
MultiSiteIkas.Rag/
  Embedding/
    IEmbeddingClient.cs
    OpenAiEmbeddingClient.cs       -- resmi OpenAI SDK
  Vector/
    IVectorStore.cs                -- Upsert, SearchTopK (metadata filter ile)
    PgVectorStore.cs               -- Npgsql + Pgvector
  Chunking/
    ProductSnapshotBuilder.cs      -- Product + son 30g history → metin
    TransferErrorBuilder.cs        -- failed transfer + context → metin
  IRagService.cs
  RagService.cs                    -- orkestratör: embed query → search → rank/filter
  MultiSiteIkas.Rag.csproj
```

### Akış

1. **`EmbedProductSnapshotJob`** *(Hangfire, XML pull sonrası)* — değişen SKU'lar için snapshot metni üret → `OpenAiEmbeddingClient.EmbedAsync` → `PgVectorStore.UpsertAsync`.
2. **`EmbedTransferErrorJob`** *(Hangfire, transfer job sonunda)* — `status=failed` olanları embed et.
3. **`RagCleanupJob`** *(Hangfire, haftalık)* — silinmiş/eski chunk'ları temizle.

**Retrieval:** `IRagService.SearchAsync(query, filter)` → sorguyu embed et → `PgVectorStore.SearchTopKAsync(vec, metadataFilter, k=6)` → sonucu MCP tool response'u olarak dön. LLM çağrısı burada yok; sonucu client'ın LLM'i yorumlar.

**Guardrail:** Metadata filter'da `company_id` zorunlu (role'e göre set edilir) — supplier sadece kendi `source_company_id`'sini, merchant sadece kendi `target_company_id`'leriyle eşleşen chunk'ları görür.

---

## 8. Bildirim / Alarm Altyapısı *(Faz 2 ✓ uygulandı)*

**Trigger'lar:**
- Fiyat değişimi ≥ %X (varsayılan %15, kural-başına ayarlanır)
- Ürün silindi (XML'den düştü)
- Transfer N kez üst üste başarısız (varsayılan N=3)

**Pattern:** XML diff servisi (`ProductDiffService`) bir `IDomainEventPublisher` üzerinden in-process event yayınlar (`ProductChangedEvent`, `ProductDeletedEvent`, `TransferFailedEvent`). `NotificationHandler` event'leri tüketir, `notification_rules`'da eşleşen aktif kuralı bulur, eşiği aşarsa her uygun kullanıcı için `notifications` tablosuna kayıt yazar.

**Hedef kullanıcı çözümlemesi:**
- `ProductChangedEvent` / `ProductDeletedEvent` → admin + supplier(sourceCompanyId) + o `xml_source`'u kullanan tüm aktif `site_mapping`'lerin `target_company_id`'leri için merchant'lar.
- `TransferFailedEvent` → admin + merchant(targetCompanyId).

**Delivery:**
- ✓ **In-app inbox** (`GET /api/notifications`) — Faz 2'de hazır.
- Opsiyonel **email** (SendGrid veya SMTP) — Faz 2c'de eklenecek, kullanıcı per-rule açar.

---

## 9. Faz Sırası ve Durum

### ✓ Faz 1 — XML → İkas senkronu (mevcut)

Hobizubi XML pull, filter/pricing/mapping servisleri, İkas GraphQL transfer, Hangfire job'ları, dashboard stat endpoint'i, JWT auth, admin seed.

### ✓ Faz 2 — Değişim takibi + rol + bildirim (tamamlandı)

**Eklendi:**
- `supplier` + `merchant` rolleri (`AuthController`, `DashboardController`, `NotificationHandler`)
- Migration `003_history_and_notifications.sql` → `product_history`, `notification_rules`, `notifications` + 3 seed kural
- Entity'ler: `ProductHistory`, `Notification`, `NotificationRule`
- Repository'ler: `ProductHistoryRepository`, `NotificationRepository`, `NotificationRuleRepository`
- Repository eklemeleri: `IProductRepository.GetAllByXmlSourceIdAsync`, `IAppUserRepository.GetByRoleAsync`
- `MultiSiteIkas.Core/Events/` — `IDomainEvent`, `IDomainEventHandler<T>`, `IDomainEventPublisher`, `InProcessDomainEventPublisher`, `ProductChangedEvent`, `ProductDeletedEvent`, `TransferFailedEvent`, `ProductFieldChange`
- `ProductDiffService` — upsert öncesi/sonrası diff, history yazar, event publish eder
- `NotificationHandler` — 3 event'i tüketir, kural + hedef kullanıcı çözer, notification üretir
- `XmlPullService` entegrasyonu — snapshot → upsert → diff → events
- API endpoint'leri:
  - `GET /api/products/sku/{sku}/history?days=30`
  - `GET /api/notifications?unreadOnly&limit`
  - `GET /api/notifications/unread-count`
  - `PATCH /api/notifications/{id}/read`
  - `PATCH /api/notifications/read-all`
  - `GET /api/notifications/rules` (admin/supplier/merchant)
  - `POST/PUT/DELETE /api/notifications/rules/{id}` (admin)
- `DashboardController` → supplier case (xml_source + source_company_id üzerinden)
- DI: API + Worker Program.cs'e event publisher, handler, diff service kaydı

### ✓ Faz 3c — MCP Server (iskelet tamam, stdio + 5 tool)

Tamamlandı:
1. `MultiSiteIkas.McpServer` projesi sln'de, `ModelContextProtocol` NuGet.
2. stdio host + `ping`, `search_products`, `get_product_history`, `get_failed_transfers`, `get_transfer_stats`.
3. Migration `004_mcp_api_keys.sql` + `McpApiKey` entity/repo. Admin endpoint: `POST/GET/DELETE /api/mcp-keys`.
4. `ApiKeyAuthenticator` (BCrypt + 60 sn `IMemoryCache`) + `UserContext` (AsyncLocal).
5. `McpQueryService` — role-aware SQL (admin / supplier → source_company_id / merchant → product_transfers.target_company_id JOIN).
6. `claude_desktop_config.example.json` + `MultiSiteIkas.McpServer/README.md`.

Kalan:
- **HTTP+SSE transport** — stdio tek client için. Uzak LLM client'ları için SSE ile aynı tool'ları aç.
- **Resource endpoints** — `ikas://product/{sku}`, `ikas://company/{id}/summary` (opsiyonel).
- **search_products** Faz 3a bitince pgvector'e geçecek; shape aynı kalır.

### ⏭ Faz 3a + 3b — Rag kütüphanesi + embedding job'ları

1. `pgvector` extension enable, `rag_chunks` migration.
2. `MultiSiteIkas.Rag` projesi: `IEmbeddingClient` (OpenAI), `IVectorStore` (pgvector + Npgsql), `IRagService`.
3. `ProductSnapshotBuilder` + `TransferErrorBuilder`.
4. `EmbedProductSnapshotJob` + `EmbedTransferErrorJob` Hangfire tanımla.
5. MCP'deki `search_products` tool'unu trigram'dan vector'e geçir.
6. İsteğe bağlı: MCP'ye `ask_product_change(sku, question)` tool'u — snapshot + history retrieval dönderir.

### ⏭ Faz 2c — İnce Next.js UI

1. `dashboard-web/` iskelesi, auth (JWT fetch), protected routes.
2. `/admin/users`, `/admin/mcp-keys`, `/admin/companies` ekranları.
3. `/settings/site-mappings`, `/settings/notification-rules`.
4. `/notifications` inbox, `/status` son 24 saat özeti.
5. Opsiyonel: İkas custom app paketlemesi değerlendirme.

### ⏭ Faz 4 — Opsiyonel/ileri

- İkas custom app (merchant deneyimini İkas admin içinde gömmek).
- Email delivery (SendGrid).
- Observability: OpenTelemetry + log aggregation.
- Chat UI (Next.js) — gerçek talep oluşursa (Anthropic Claude Haiku 4.5).

---

## 10. Kararlar

### Verildi
- Frontend: Next.js, ama **ince** — chat ve veri tarama UI'ı değil.
- LLM (opsiyonel chat): Anthropic Claude Haiku 4.5.
- Embedding: OpenAI `text-embedding-3-small` (1536 dim).
- MCP birincil arayüz; UI ikincil.
- Supplier ↔ merchant iletişim: dolaylı (veri senkronu) + alarm/bildirim.
- MCP transport: önce stdio, sonra HTTP/SSE.
- Vector store: **pgvector** (ek servis yok, PostgreSQL extension).
- RAG framework: **thin custom** (SK/Kernel Memory değil).

### Açık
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
OpenAI:ApiKey                    # embedding (Faz 3a)
OpenAI:EmbeddingModel = text-embedding-3-small
Anthropic:ApiKey                 # Faz 2c chat (opsiyonel)
Rag:TopK = 6
Mcp:Transport = stdio|http|both  # Faz 3c
```

MCP client'larına verilen `sk_mcp_...` key'leri `mcp_api_keys.key_hash` olarak **sadece hash** halinde saklanır; oluşturma anında kullanıcıya bir kez gösterilir.
