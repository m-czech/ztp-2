# Laboratorium 2 – system powiadomień (C# / .NET 8)

System do tworzenia, planowania i **symulowanej** wysyłki powiadomień (e-mail, push).
Stos technologiczny zgodny z wariantem C# z instrukcji:

| Element | Technologia | Rola |
|---|---|---|
| API | **ASP.NET Core Web API** (.NET 8) | tworzenie, podgląd, wymuszenie wysyłki i anulowanie powiadomień |
| Planowanie | **Hangfire** (magazyn w PostgreSQL) | uruchomienie wysyłki o określonej godzinie |
| Kolejki | **MassTransit + RabbitMQ** | routing do niezależnych instancji kanałów |
| Trwałość | **Entity Framework Core + PostgreSQL** | przechowywanie powiadomień i dostarczeń |
| Uruchomienie | **Docker Compose** | cały system w kontenerach |

---

## Szybki start

Wymagany jest tylko Docker.

```bash
docker compose up --build -d
```

| Adres | Opis |
|---|---|
| http://localhost:5080/swagger | Swagger UI – dokumentacja i testowanie API |
| http://localhost:5080/hangfire | Panel Hangfire – zaplanowane i wykonane zadania |
| http://localhost:15672 | Panel RabbitMQ (login/hasło: `notifications` / `notifications`) |
| `localhost:5433` | PostgreSQL (`notifications` / `notifications`, baza `notifications`) |

Testy jednostkowe (również w kontenerze):

```bash
docker compose --profile test run --rm tests
```

Logi wysyłki (kto, co i kiedy dostarczył):

```bash
docker compose logs -f email-worker push-worker
```

Zatrzymanie i usunięcie danych: `docker compose down -v`.

---

## Architektura

```
                    ┌──────────────────────────────── kontener "api" ───────────────────────────────┐
  POST /api/        │  NotificationsController ──► NotificationService                              │
  notifications ───►│        │                         │ 1. INSERT (status Scheduled)               │
                    │        │                         │ 2. Hangfire.Schedule(kolejka high/low, czas) │
                    │        ▼                         ▼                                            │
                    │  Hangfire Server  ──(o czasie)──► NotificationDispatchJob                      │
                    │                                   │ • ponowne sprawdzenie ciszy nocnej         │
                    │                                   │ • Publish (priorytet RabbitMQ 9 / 1)        │
                    │                                   │ • UPDATE Scheduled → Queued                │
                    └───────────────────────────────────┼────────────────────────────────────────────┘
                                                        ▼
                     RabbitMQ:  exchange EmailDeliveryRequested ──► kolejka notifications-email (x-max-priority=10)
                                exchange PushDeliveryRequested  ──► kolejka notifications-push  (x-max-priority=10)
                                                        │                              │
                         ┌──────────────────────────────┘                              └──────────────┐
                         ▼                                                                            ▼
          ┌── kontener "email-worker" (N instancji) ──┐                       ┌── kontener "push-worker" (N instancji) ──┐
          │ EmailDeliveryConsumer                     │                       │ PushDeliveryConsumer                     │
          │ • licznik prób w DB (max 3)               │                       │ (ten sam mechanizm)                      │
          │ • symulacja dostawcy (opóźnienie, błędy)  │                       │                                          │
          │ • INSERT deliveries (UNIQUE) + → Sent     │                       │                                          │
          └───────────────────────────────────────────┘                       └──────────────────────────────────────────┘
                         │                                                                            │
                         └────────────────────────────► PostgreSQL ◄───────────────────────────────────┘
                                         (notifications, deliveries, schemat hangfire)
```

Kontenery w `docker-compose.yml`:

| Usługa | Opis |
|---|---|
| `postgres` | baza danych: powiadomienia, dostarczenia oraz magazyn Hangfire |
| `rabbitmq` | broker komunikatów (trwałe kolejki priorytetowe) |
| `migrator` | jednorazowy kontener: nakłada migracje EF Core i kończy działanie |
| `api` | REST API + serwer Hangfire (planowanie i dyspozycja) |
| `email-worker` | **osobna instancja serwera** obsługująca wyłącznie kanał e-mail |
| `push-worker` | **osobna instancja serwera** obsługująca wyłącznie kanał push |
| `tests` | (profil `test`) uruchamia testy jednostkowe |

Oba workery to ten sam obraz (`Notifications.ChannelWorker`), a kanał wybiera zmienna `Worker__Channel=Email|Push`.
Każdy kanał można skalować niezależnie, np. `docker compose up -d --scale email-worker=3`.

### Cykl życia powiadomienia

```
Scheduled ──► Queued ──► Sent
    │            └─────► Failed      (po 3 nieudanych próbach)
    └──► Cancelled                   (tylko dopóki Scheduled)
```

---

## Realizacja wymagań

| Wymaganie z instrukcji | Realizacja |
|---|---|
| Tworzenie powiadomień z treścią, kanałem (push/e-mail), strefą czasową i odbiorcą | `POST /api/notifications`; pola `content`, `channel`, `timeZone` (IANA, np. `Europe/Warsaw`), `recipient`; walidacja (nieznana strefa lub data z przeszłości dają 400) |
| Planowanie symulacji wysyłki na dokładną datę i godzinę | pole `scheduledAt`: bez offsetu oznacza czas **lokalny odbiorcy**, z offsetem lub `Z` czas absolutny; Hangfire `Schedule(...)` uruchamia dyspozycję o tej chwili (polling co 1 s) |
| Kanały działają niezależnie, każdy na osobnej instancji serwera | osobne typy komunikatów, exchange'e i kolejki (`notifications-email`, `notifications-push`); osobne procesy i kontenery `email-worker` i `push-worker`; awaria jednego kanału nie wpływa na drugi |
| Dostarczenie dokładnie raz, bez duplikatów i bez pominięć; 3 próby w razie problemów | idempotentny konsument, unikalny indeks `deliveries.NotificationId`, licznik prób w bazie, retry MassTransit z back-offem (2 s, 5 s, 10 s), opis niżej |
| Powiadomienia przechowywane do momentu wysłania niezależnie od obciążenia | zapis w PostgreSQL **przed** odpowiedzią API; zadania Hangfire w PostgreSQL; trwałe kolejki i komunikaty RabbitMQ (publisher confirms); kolejki deklarowane także po stronie API, więc komunikaty czekają nawet gdy worker nie działa |
| Wysyłka niezależna od momentu utworzenia, uporządkowana i niezawodna | API tylko zapisuje i planuje; dyspozycja (Hangfire) i dostarczenie (worker) działają asynchronicznie; automatyczne ponowienia Hangfire przy awarii infrastruktury; `OrphanReconcilerJob` co minutę planuje powiadomienia, które nie dostały zadania (np. awaria między INSERT a Schedule) |
| Priorytety (niski/wysoki): wysoki ma większą szansę dotrzeć pierwszy | Hangfire: kolejki `high` przed `low`; RabbitMQ: kolejki priorytetowe (`x-max-priority=10`), priorytet komunikatu 9 lub 1; mały `PrefetchCount`, żeby priorytet faktycznie działał |
| Wymuszenie natychmiastowej wysyłki i anulowanie zaplanowanej | `POST /api/notifications/{id}/send-now` i `POST /api/notifications/{id}/cancel`, warunkowe przejścia statusu (`WHERE Status = 'Scheduled'`), 409 dla innych statusów |
| Lokalne strefy czasowe i unikanie pór nocnych | `QuietHoursPolicy` (domyślnie 22:00–08:00 czasu **lokalnego odbiorcy**) przy tworzeniu i ponownie przy dyspozycji; obsługa zmian czasu (DST); `send-now` świadomie pomija ciszę nocną |

---

## Gwarancja „dokładnie raz”

Transport (Hangfire i RabbitMQ) daje gwarancję **co najmniej raz**: komunikat może zostać
dostarczony ponownie, np. po restarcie workera albo ponownym wykonaniu zadania Hangfire.
Efekt **dokładnie raz** zapewnia warstwa aplikacji:

1. **Brak pominięć.**
   - Powiadomienie trafia do bazy, zanim API odpowie `201`.
   - Dyspozytor najpierw **publikuje** komunikat (z potwierdzeniem brokera), a dopiero potem zmienia status na `Queued`.
     Awaria pomiędzy tymi krokami powoduje ponowne wykonanie zadania przez Hangfire i najwyżej duplikat, nigdy utratę.
   - Kolejki i komunikaty są trwałe. Komunikat jest potwierdzany (ack) dopiero po zakończeniu obsługi,
     więc zabicie workera w trakcie obsługi oddaje komunikat do kolejki.
2. **Brak duplikatów.**
   - Konsument pomija komunikaty dla powiadomień w statusie `Sent`, `Cancelled` lub `Failed`.
   - Symulowane dostarczenie to `INSERT` do tabeli `deliveries`, która ma **unikalny indeks na `NotificationId`**.
     Zapis wykonuje się w **jednej transakcji** ze zmianą statusu na `Sent`.
     Dwa równoległe duplikaty (np. dwie instancje workera) nie mogą więc dać dwóch dostarczeń:
     drugi dostaje błąd unikalności, transakcja jest wycofywana, a komunikat potwierdzany jako duplikat.
3. **Trzy próby.**
   - Licznik `Attempts` jest zwiększany atomowo w bazie przed każdą próbą, więc przetrwa restart workera.
   - Nieudana próba z `Attempts < 3` rzuca wyjątek, a MassTransit ponawia ją z opóźnieniem.
     Trzecia nieudana próba ustawia status `Failed` (z `LastError`), a komunikat zostaje potwierdzony.

Weryfikacja: `GET /api/stats` zwraca `duplicateDeliveries`, które zawsze wynosi 0.

---

## Symulacja dostawców

Żadna prawdziwa wiadomość nie jest wysyłana. Worker symuluje dostawcę (SMTP lub bramkę push):

| Ustawienie (zmienna środowiskowa) | Domyślnie | Znaczenie |
|---|---|---|
| `Simulation__MinLatencyMs` / `Simulation__MaxLatencyMs` | 100 / 600 | losowe opóźnienie „wysyłki” |
| `Simulation__FailureRate` | 0.1 | prawdopodobieństwo losowego, przejściowego błędu w pojedynczej próbie |
| `Simulation__AlwaysFailMarker` | `fail` | odbiorca zawierający ten tekst **zawsze** zawodzi: 3 próby, potem `Failed` |
| `Simulation__FlakyMarker` | `flaky` | odbiorca zawodzi we wszystkich próbach poza ostatnią: retry kończy się sukcesem |
| `Worker__MaxAttempts` | 3 | maksymalna liczba prób |

Przy `FailureRate = 0.1` mniej więcej 1 na 1000 powiadomień trafi na trzy losowe błędy z rzędu
i zakończy się statusem `Failed`. To zamierzone zachowanie symulacji. Ustawienie
`Simulation__FailureRate: "0"` w `docker-compose.yml` wyłącza losowe błędy.

Każde dostarczenie jest widoczne jako rekord w „skrzynce odbiorcy” (`GET /api/deliveries`).
Rekord zawiera czas lokalny odbiorcy, numer udanej próby oraz nazwę instancji workera, która go dostarczyła.

---

## API

| Metoda | Ścieżka | Opis |
|---|---|---|
| `POST` | `/api/notifications` | utworzenie i zaplanowanie powiadomienia |
| `GET` | `/api/notifications?status=&channel=&recipient=&limit=` | lista powiadomień |
| `GET` | `/api/notifications/{id}` | szczegóły (z rekordem dostarczenia) |
| `POST` | `/api/notifications/{id}/send-now` | wymuszenie natychmiastowej wysyłki (202, 404 lub 409) |
| `POST` | `/api/notifications/{id}/cancel` | anulowanie zaplanowanej wysyłki (202, 404 lub 409) |
| `GET` | `/api/deliveries?recipient=&channel=&limit=` | symulowane skrzynki odbiorców |
| `GET` | `/api/stats` | statystyki: statusy, dostarczenia per kanał i per instancja, liczba duplikatów |
| `GET` | `/health` | health check |

Przykład:

```bash
curl -X POST http://localhost:5080/api/notifications \
  -H "Content-Type: application/json" \
  -d '{
        "recipient": "jan.kowalski@example.com",
        "channel": "Email",
        "content": "Twoje zamówienie zostało wysłane.",
        "timeZone": "Europe/Warsaw",
        "priority": "High",
        "scheduledAt": "2026-12-01T09:30:00"
      }'
```

Odpowiedź (skrócona):

```json
{
  "id": "4a254cca-2379-43f6-af72-5791634e3574",
  "status": "Scheduled",
  "requestedSendAtUtc": "2026-12-01T08:30:00+00:00",
  "sendAtUtc": "2026-12-01T08:30:00+00:00",
  "sendAtLocal": "2026-12-01 09:30:00 +01:00",
  "quietHoursAdjusted": false
}
```

| Pole żądania | Wymagane | Opis |
|---|---|---|
| `recipient` | tak | adres e-mail lub identyfikator urządzenia/użytkownika |
| `channel` | tak | `Email` lub `Push` |
| `content` | tak | treść (maks. 4000 znaków) |
| `timeZone` | tak | strefa czasowa odbiorcy (IANA, np. `Europe/Warsaw`, `Asia/Tokyo`) |
| `priority` | nie | `Low` (domyślnie) lub `High` |
| `scheduledAt` | nie | ISO 8601; bez offsetu oznacza czas lokalny odbiorcy; brak pola oznacza wysyłkę od razu |

Więcej przykładów znajduje się w [requests.http](requests.http).

---

## Scenariusze demonstracyjne

Wszystkie scenariusze sprawdzono na uruchomionym systemie (`docker compose up`).

1. **Planowanie.** Utwórz powiadomienie z `scheduledAt` za około 30 s. Status zmienia się
   `Scheduled → Queued → Sent` dokładnie o zadanej porze (logi `push-worker` / `email-worker`, panel Hangfire).
2. **Cisza nocna.** Wybierz strefę, w której jest teraz noc (np. `Asia/Tokyo` wieczorem czasu polskiego).
   Odpowiedź ma `quietHoursAdjusted: true`, a `sendAtLocal` wskazuje `08:00` czasu odbiorcy.
3. **Wymuszenie wysyłki.** `POST .../send-now` na powiadomieniu z punktu 2 dostarcza je od razu, mimo nocy.
4. **Anulowanie.** `POST .../cancel` na zaplanowanym powiadomieniu daje status `Cancelled`, zadanie Hangfire jest usuwane
   i nic nie zostaje dostarczone. Ponowne anulowanie zwraca `409`.
5. **Trzy próby.** Odbiorca `fail@example.com` daje 3 wpisy „attempt x/3 failed” w logach, a potem status `Failed`
   (`attempts: 3`). Odbiorca `flaky@example.com` przechodzi dwie porażki i dostarczenie w 3. próbie.
6. **Priorytety.** Zatrzymaj `push-worker` (`docker compose stop push-worker`), utwórz 200 powiadomień `Low`
   i 20 `High`, a następnie uruchom go ponownie. W teście wszystkie 20 powiadomień `High` dostarczono
   na pozycjach 1–24 (spośród 219), a `Low` średnio na pozycji 120.
7. **Dokładnie raz przy skalowaniu i awarii.** Uruchom `docker compose up -d --scale email-worker=2`, wyślij serię 300 e-maili
   i w trakcie zabij jeden worker (`docker kill notifications-email-worker-1`), po czym uruchom go ponownie.
   W teście wszystkie 300 zostały obsłużone, dostarczenia rozłożyły się na obie instancje (152/147),
   a `GET /api/stats` pokazało `duplicateDeliveries: 0`.
8. **Trwałość przy niedziałającym workerze.** Uruchom tylko `docker compose up -d api` (bez workerów) i utwórz powiadomienia.
   Komunikaty czekają w trwałej kolejce RabbitMQ i zostają dostarczone po uruchomieniu workerów.

Przydatne zapytanie SQL (kolejność dostarczeń wg priorytetu):

```bash
docker compose exec postgres psql -U notifications -d notifications -c \
 'select n."Priority", d."DeliveredAtUtc", d."WorkerInstance" from deliveries d join notifications n on n."Id" = d."NotificationId" order by d."DeliveredAtUtc" limit 30;'
```

---

## Struktura projektu

```
NotificationSystem.sln
docker-compose.yml
src/
  Notifications.Contracts/      komunikaty: EmailDeliveryRequested, PushDeliveryRequested, nazwy kolejek, priorytety
  Notifications.Core/           encje (Notification, DeliveryRecord), DbContext, migracje EF,
                                QuietHoursPolicy, TimeZones (konwersje stref, DST)
  Notifications.Api/            kontrolery, NotificationService, walidacja,
                                Hangfire: NotificationDispatchJob, OrphanReconcilerJob, DeliveryPublisher
  Notifications.ChannelWorker/  host konsumenta jednego kanału: DeliveryConsumer<T>, DeliverySimulator
tests/
  Notifications.Tests/          testy xUnit: cisza nocna, strefy czasowe, walidacja żądań
```

## Konfiguracja

Wszystkie ustawienia są przekazywane zmiennymi środowiskowymi w `docker-compose.yml`:

| Zmienna | Opis |
|---|---|
| `ConnectionStrings__Notifications` | połączenie z PostgreSQL |
| `RabbitMq__Host`, `RabbitMq__Username`, `RabbitMq__Password` | połączenie z RabbitMQ |
| `QuietHours__Enabled`, `QuietHours__Start`, `QuietHours__End` | cisza nocna (domyślnie 22:00–08:00 czasu lokalnego odbiorcy) |
| `Worker__Channel` | kanał obsługiwany przez instancję workera (`Email` lub `Push`) |
| `Worker__MaxAttempts`, `Worker__PrefetchCount`, `Worker__ConcurrentMessageLimit` | próby i współbieżność workera |
| `Hangfire__WorkerCount` | liczba wątków serwera Hangfire |

## Uwagi i ograniczenia

- Panel Hangfire jest dostępny bez logowania, co jest uproszczeniem na potrzeby laboratorium.
- Cisza nocna jest sprawdzana przy tworzeniu i przy dyspozycji. Komunikat, który już trafił do kolejki RabbitMQ,
  zostanie dostarczony nawet wtedy, gdy worker był długo wyłączony i nadrabia zaległości w nocy.
- Priorytet zwiększa szansę na wcześniejsze dostarczenie, ale nie daje ścisłej kolejności. Komunikaty już pobrane
  przez workera (prefetch) oraz ponawiane próby nie są przestawiane. Tak też brzmi wymaganie („większa szansa”).
