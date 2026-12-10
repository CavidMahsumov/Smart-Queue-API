# Smart Queue API

Bu, xidmət mərkəzi üçün yazdığım növbə API-sidir. Müştəri növbəyə yazılır, operator "növbəti" basıb sıradakını çağırır, müştəri də neçənci olduğuna baxa bilir.

Burada ən vacib məsələ bu idi: iki operator eyni anda "növbəti" bassa, eyni müştəri iki dəfə çağırılmamalıdır. Bunu necə həll etdiyimi aşağıda ayrıca yazmışam, 100 paralel sorğu ilə də test etmişəm.

**İstifadə etdiklərim:** .NET 9, EF Core 9, PostgreSQL 16, Swagger, Docker

---

## Necə işə salmaq olar

### Docker ilə (ən rahatı)

```bash
docker compose up -d --build
```

Bu qədər. Baza da, API də birlikdə qalxır.

- Swagger: http://localhost:8080/swagger
- API: http://localhost:8080/api/queue

Cədvəli əl ilə yaratmaq lazım deyil, API başlayanda migration özü işləyir.

### Docker olmadan (.NET 9 SDK lazımdır)

Bazanı yenə Docker-də qaldırıram, API-ni isə lokalda işə salıram:

```bash
docker compose up -d db
cd src/SmartQueue.Api
dotnet run
```

Swagger: http://localhost:5097/swagger

Baza `5433` portundadır. 5432 kompüterimdə başqa layihənin bazası ilə məşğul olduğu üçün bu portu seçdim.

---

## Endpoint-lər

| Metod | URL | Nə edir | Cavab |
|---|---|---|---|
| `POST` | `/api/queue` | Müştərini növbəyə yazır | `201`, ad boşdursa `400` |
| `GET` | `/api/queue` | Gözləyənləri sıra ilə qaytarır | `200` |
| `GET` | `/api/queue/{id}` | Müştərini və neçənci olduğunu qaytarır | `200`, tapılmasa `404` |
| `POST` | `/api/queue/next` | Hazırkı müştərini bitirir, növbətini çağırır | `200`, növbə boşdursa `404` |
| `DELETE` | `/api/queue/{id}` | Müştərini növbədən silir | `204`, tapılmasa `404`, gözləmirsə `409` |

Xətaların hamısını eyni formatda qaytarıram (`ProblemDetails`):

```json
{ "title": "Növbədə gözləyən müştəri yoxdur", "status": 404 }
```

### Nümunə

Növbəyə yazılmaq:

```http
POST /api/queue
{ "name": "Leyla" }
```
```json
201 Created
{ "id": 3, "name": "Leyla", "status": "Waiting", "createdAt": "2026-12-08T10:15:00Z", "position": 1 }
```

Növbətini çağırmaq:

```http
POST /api/queue/next
```
```json
200 OK
{ "id": 3, "name": "Leyla", "status": "Serving", "createdAt": "2026-12-08T10:15:00Z", "position": null }
```

`position` müştərinin neçənci olduğunu göstərir. Onu belə hesablayıram: bu müştəridən əvvəl yazılan və hələ gözləyən adamların sayı + 1. Müştəri artıq çağırılıbsa, `position` boş (`null`) gəlir.

Postman ilə yoxlamaq istəsəniz, kolleksiya burdadır: [`postman/SmartQueue.postman_collection.json`](postman/SmartQueue.postman_collection.json)

---

## Database

Bir cədvəl var: `customers`

| Sütun | Tip | Qeyd |
|---|---|---|
| `id` | `integer` | Avtomatik artır |
| `name` | `varchar(100)` | Boş ola bilməz |
| `created_at` | `timestamptz` | Növbəyə yazıldığı vaxt (UTC). Sıra buna görə gedir |
| `status` | `varchar(20)` | `Waiting`, `Serving` və ya `Completed` |

`(status, created_at)` üzərində index qoymuşam. Çünki həm `/next`, həm də "neçənciyəm" sorğusu hər dəfə gözləyənləri vaxta görə axtarır. Index olmasa, cədvəl böyüdükcə bu sorğular yavaşlayar.

Statuslar belə dəyişir:

```
Waiting ──/next──▶ Serving ──növbəti /next──▶ Completed
   │
   └──DELETE──▶ silinir
```

Yəni operator hər dəfə "növbəti" basanda indiki müştəri `Completed` olur, sıradakı isə `Serving`. Ona görə eyni anda yalnız bir nəfər `Serving` olur, tapşırıqdakı nümunədə də belədir.

---

## `/next`: eyni müştəri iki dəfə çağırılmasın deyə nə etdim

### Problem nədir

Ən sadə yol belə olardı: əvvəl ilk gözləyən müştərini tapıram (`SELECT`), sonra onu `Serving` edirəm (`UPDATE`). Amma iki operator eyni anda bassa, nə olur?

```
Operator A: SELECT → Leyla
Operator B: SELECT → Leyla   (Leyla hələ Waiting-dir)
Operator A: UPDATE Leyla → Serving
Operator B: UPDATE Leyla → Serving
```

Leyla iki dəfə çağırıldı. Problem `SELECT` ilə `UPDATE` arasındakı boşluqdadır: o anda ikinci sorğu girib eyni şeyi oxuyur.

Bizim `/next`-də iş bir az da çətindir, çünki o iki iş görür: indiki müştərini bitirir və növbətini çağırır. Bu ikisi də bütöv olmalıdır.

### Həll

Kod [`QueueService.CallNextAsync`](src/SmartQueue.Api/Services/QueueService.cs) metodundadır. SQL tərəfdən belə görünür:

```sql
BEGIN;

SELECT pg_advisory_xact_lock(7001);

UPDATE customers SET status = 'Completed' WHERE status = 'Serving';

UPDATE customers SET status = 'Serving'
WHERE id = (
    SELECT id FROM customers
    WHERE status = 'Waiting'
    ORDER BY created_at, id
    LIMIT 1
    FOR UPDATE SKIP LOCKED
)
RETURNING *;

COMMIT;
```

Burada üç şey birlikdə işləyir:

**1. Transaction.** Bütün addımlar ya birlikdə olur, ya heç biri olmur. Ortada xəta çıxsa, hər şey geri qayıdır. "Murad bitdi, amma Leyla çağırılmadı" kimi yarımçıq vəziyyət qalmır.

**2. Advisory lock (`pg_advisory_xact_lock`).** Bunu bir açar kimi düşünün. Birinci `/next` açarı götürür, ikinci `/next` gəlir və açarın qayıtmasını gözləyir. Birinci bitəndə (COMMIT) açar avtomatik qayıdır, ikinci girir və artıq yenilənmiş vəziyyəti görür. Ona görə ikisi heç vaxt eyni müştərini götürə bilmir. Gözləmə də çox qısadır, bir neçə millisaniyə. Bu kilid yalnız `/next`-ə təsir edir, növbəyə yazılmaq və siyahıya baxmaq gözləmir.

**3. Row lock (`FOR UPDATE SKIP LOCKED`).** Seçdiyim müştərinin sətrini kilidləyirəm ki, iş bitənə qədər başqası ona toxunmasın. `SKIP LOCKED` isə belə deyir: həmin sətri başqa əməliyyat (məsələn `DELETE`) artıq tutubsa, gözləmə, növbətini götür. `SELECT` və `UPDATE` də bir SQL-dədir, arada boşluq qalmır.

Kilidin bazada olması vacibdir. C#-dakı `lock` yalnız bir server daxilində işləyir. API bir neçə serverdə işləsə, hər birinin öz `lock`-u olar və bir-birini görməzlər. Bazadakı kilidi isə hamı görür.

### Niyə başqa yolları seçmədim

- **Optimistic locking (`RowVersion`):** işləyir, amma paralel sorğuların hamısı eyni sətrə düşür. Biri uğurlu olur, qalanları xəta alıb yenidən cəhd etməlidir. Sorğu çox olanda bu, çoxlu təkrar deməkdir.
- **`SERIALIZABLE`:** bu da düzgündür, amma konflikt olanda xəta verir və yenə təkrar cəhd lazımdır.
- **C# `lock`:** yuxarıda yazdığım kimi, yalnız bir serverdə işləyir.
- **Təkcə `FOR UPDATE SKIP LOCKED`:** əvvəlcə bunu yoxladım. Eyni müştəri iki dəfə çağırılmırdı, amma paralel sorğular "indikini bitir" addımında bir-birini görmürdü. Testdən sonra bazada bir neçə `Serving` qalırdı. Advisory lock-u buna görə əlavə etdim.

`DELETE`-də də eyni yanaşmanı işlətdim. Yoxlama və silmə bir SQL-dədir (`WHERE id = @id AND status = 'Waiting'`). Ona görə `/next` ilə eyni anda gələn `DELETE` artıq çağırılmış müştərini silə bilmir və `409` qaytarır.

### Test

[`tests/concurrency-test.ps1`](tests/concurrency-test.ps1) skriptini yazdım. Növbəyə N nəfər yazır, sonra N dənə `/next` sorğusunu eyni anda göndərir və nəticəni yoxlayır.

```powershell
powershell -ExecutionPolicy Bypass -File tests/concurrency-test.ps1 -BaseUrl http://localhost:8080 -Count 100
```

Mənim nəticəm:

```
Paralel /next sorğusu : 100
Çağırılan müştəri     : 100
Unikal müştəri        : 100
Hazırda Serving       : 1 (gözlənilən: 1)
UĞURLU: heç bir müştəri iki dəfə çağırılmadı, yalnız 1 müştəri xidmətdədir.
```

---

## Layihənin quruluşu

```
src/SmartQueue.Api/
├── Controllers/QueueController.cs   sorğunu qəbul edir, status kodu qaytarır
├── Services/QueueService.cs         bütün məntiq burdadır
├── Data/AppDbContext.cs             EF Core və cədvəl ayarları
├── Models/                          Customer, QueueStatus
├── Dtos/                            gələn və gedən JSON modelləri
└── Migrations/                      bazanın sxemi
```

Controller-də heç bir məntiq saxlamadım. O sadəcə sorğunu qəbul edib Service-ə ötürür, nəticəyə görə də uyğun status kodunu qaytarır. Bütün iş Service-də görülür. Ad üçün validation `[Required]` və `[MaxLength(100)]` ilə gedir, səhv sorğu gələndə avtomatik `400` qayıdır. C# kodunda adlar `PascalCase`, bazada isə `snake_case`-dir (`EFCore.NamingConventions`).

## Verdiyim bəzi qərarlar

- **Müştərinin xidmətini bitirmək üçün ayrıca endpoint yoxdur.** Tapşırıqda belə endpoint yox idi. Ona görə operator "növbəti" basanda indiki müştərinin işi bitmiş sayılır.
- **Növbə boşdursa, `/next` `404` qaytarır.** Çağırılacaq adam yoxdur. Amma indiki müştəri yenə `Completed` olur, çünki operator onunla işini bitirib.
- **Yalnız gözləyən müştərini silmək olur.** Çağırılmış və ya xidməti bitmiş müştəri tarixçə kimi qalır, onu silməyə çalışanda `409` qaytarıram.
- **Sıra `created_at`-ə görədir.** İki nəfər eyni anda yazılsa, `id`-yə baxıram. Ona görə sıra həmişə eyni çıxır.
- **Bir xidmət nöqtəsi.** Tapşırıqdakı modeldə operator və ya masa sahəsi yoxdur, ona görə sistemi bir xidmət nöqtəsi kimi qurdum. Bir neçə masa lazım olsa, cədvələ `desk` sütunu əlavə edərdim və `/next` yalnız öz masasının müştərisini bitirərdi.
