# Document Management System

Team project for the Software Engineering 3 course.

## Team

- Mahdi Abbasi
- Marko Lakic
- Kenan Sabic

## Requirements

- .NET SDK 10
- Docker with Docker Compose

Docker Compose runs the frontend, API, PostgreSQL, RabbitMQ, MinIO, Elasticsearch, and the OCR, indexing, GenAI and access log batch workers. The frontend is available on host port **4200**, the API on host port **5176**, PostgreSQL on host port **5433**, the RabbitMQ management UI on **15672**, and the MinIO console on **9001**. Port 80 remains available for other local services such as PNW.

In Development mode, the API creates a demo account on startup if it does not already exist: **admin** / **admin123**. 

## Run with Docker Compose

Create `.env` from `.env.example`. Fill in a JWT secret of at least 32 characters and the MinIO credentials, then start the containers:

```bash
cp .env.example .env
# Edit .env before starting the containers.
mkdir -p batch-data/input batch-data/archive
docker compose up --build -d
```

If `.env` already exists, edit it instead of copying over it.

Generate a JWT secret with `openssl rand -hex 32`, then set `JWT_SECRET` in `.env`. Set `MINIO_ROOT_USER` and a strong `MINIO_ROOT_PASSWORD` there as well. Keep the same values between runs. The `.env` file is ignored by Git; `.env.example` documents the required variables.

Start the containers with `docker compose up --build`. Compose reads `.env` automatically and passes `JWT_SECRET` to the API as `Jwt__SecretKey`. An exported `JWT_SECRET` overrides the value in `.env`. The API requires a JWT secret of at least 32 characters. Compose also starts MinIO, creates its persistent `documents` bucket, and makes the console available at `http://localhost:9001`.

The frontend is at `http://localhost:4200`, the API is at `http://localhost:5176` and Swagger UI is at `http://localhost:5176/swagger`. Run `docker compose down` to stop the containers; the database volume remains available for the next run.

Compose waits for Elasticsearch to become healthy before starting the API and indexing worker.

## Run the API locally

From the repository root:

1. Create `c#/server/Api/appsettings.Local.json` from the example.
2. In the new file, replace the PostgreSQL password placeholder with the password in `docker-compose.yml` (`dsmpassword` for the provided development setup). Replace the JWT secret placeholder with a secret of at least 32 characters. The local settings file is ignored by Git.
3. Also copy the MinIO credentials from `.env` to the local settings file.
4. Start the supporting services:

   ```bash
   docker compose up -d postgres rabbitmq minio-init elasticsearch ocr-worker
   ```

5. Start the API in Development mode:

   ```bash
   dotnet run --project 'c#/server/Api/Api.csproj' --launch-profile http
   ```

Use `c#/server/Api/server.http` for example requests: register or log in, copy the returned JWT into `@token`, and copy created document and folder IDs into the variables at the top. Stop the Compose API before running the API locally because both use port 5176. For the complete upload-to-search flow, use the full Compose setup, which also runs the indexing worker.

Run the backend unit tests with:

```bash
dotnet test 'c#/server/server.sln' --filter 'Category!=Integration'
```

## Sprint 6 integration test: folder upload

The integration test `AdminCanCreateFolderAndUploadProbePdfIntoIt` exercises the running API: it logs in, creates `test ordner`, uploads `c#/server/Tests/TestData/probe.pdf` into that folder, and verifies the saved document through the API. It checks that both delete requests succeed.

Start the required services and API first:

```bash
docker compose up --build -d api
```

Once Swagger is reachable at `http://localhost:5176/swagger`, run the integration test from the repository root:

```bash
dotnet test 'c#/server/Tests/Tests.csproj' --filter Category=Integration
```

The test uses `http://localhost:5176` and the Development demo account `admin` / `admin123` by default. Override these with `INTEGRATION_TEST_BASE_URL`, `INTEGRATION_TEST_USERNAME`, and `INTEGRATION_TEST_PASSWORD` if needed. The API, PostgreSQL and MinIO must be reachable; see `.env` setup above.

## Sprint 6 batch processing

The `batch-worker` imports XML access logs from external systems. Each file has an `accessLogs` root with a `source` attribute and `access` entries. Each entry has an `id`, ISO 8601 `timestamp` with a time zone offset, `username`, `documentId`, and `action`. Use a stable event ID within each source so repeated imports can skip duplicates.

The worker creates the PostgreSQL table `access_logs` on its first run. It commits each file as a transaction, then moves the XML to the archive. Failed files stay in the input folder for the next run.

### Run the sample

From the repository root, using the default paths:

```bash
mkdir -p batch-data/input batch-data/archive
cp docs/samples/access-example.xml batch-data/input/
BATCH_RUN_ON_STARTUP=true docker compose up --build -d batch-worker
docker compose logs -f batch-worker
```

Once the log reports that the file was archived, press Ctrl+C to stop following the logs. Check the archived file and the two imported events:

```bash
ls batch-data/archive
docker compose exec -T postgres psql -U dsmuser -d dsm -c \
  "SELECT event_id, accessed_at, username, document_id, action FROM access_logs WHERE source = 'example-system' ORDER BY accessed_at;"
```

Set these options in `.env` and run `docker compose up -d batch-worker` to apply them:

| Variable | Default | Description |
|---|---|---|
| `BATCH_DAILY_AT` | `01:00` | Daily start time in UTC, in `HH:mm` format |
| `BATCH_DATA_DIR` | `./batch-data` | Host folder containing the input and archive |
| `BATCH_INPUT_DIR` | `input` | Input folder relative to `BATCH_DATA_DIR` |
| `BATCH_FILE_PATTERN` | `access-*.xml` | Filename pattern for input XML files |
| `BATCH_RUN_ON_STARTUP` | `false` | Also run immediately when the worker starts |

The archive is under `${BATCH_DATA_DIR}/archive`. With the default startup setting, the worker waits for the scheduled time.

## API overview

- `POST /api/auth/register`, `POST /api/auth/login`, `GET /api/auth/me`, `PUT /api/auth/me`
- `GET`, `POST`, `PUT`, and `DELETE` under `/api/documents`; `POST /api/documents/upload` accepts multipart form fields `Name`, `Description`, optional `ContainingFolder`, and required `File`; `GET /api/documents/search?term=...`
- `GET`, `POST`, `PUT`, and `DELETE` under `/api/folders`

Document and folder requests require `Authorization: Bearer <token>`. A folder can have a `containingFolder` ID to place it under another folder owned by the same user. A document can also have a `containingFolder` ID for one of its owner's folders, or `null` to remain outside folders. Document requests currently store metadata, including `fileName`.

## OCR and full-text search

The processing flow is:

1. The frontend uploads a PDF to `POST /api/documents/upload`.
2. The API stores the file in MinIO and its metadata in PostgreSQL, then publishes a persistent job to `ocr-jobs`.
3. The OCR worker downloads the original file from MinIO, renders PDF pages with Poppler and extracts text using Tesseract (German and English). It publishes the result to a RabbitMQ exchange, which sends a copy to `ocr-results` and `summary-jobs`.
4. The separate indexing worker consumes the result, saves `OcrText` in PostgreSQL and indexes the document in Elasticsearch.
5. The frontend calls `GET /api/documents/search?term=...`. Elasticsearch searches names, descriptions, filenames and OCR text, including fuzzy matching. Results are limited to the logged-in user and the UI displays the current folder.

The indexing worker acknowledges a successful OCR result only after both saving and indexing succeed. If PostgreSQL or Elasticsearch fails, it waits five seconds and puts the message back on the queue. Reprocessing writes the same document ID, so it updates the existing search entry. Results for deleted documents are rejected; OCR failures are logged and acknowledged.

Metadata changes and deletions also update the search index through the API. The API reindexes existing database records at startup. Search falls back to a simple database text search if Elasticsearch is unavailable; that fallback does not provide fuzzy matching.

RabbitMQ management is at `http://localhost:15672` (development login: `dsmuser` / `dsmpassword`). Elasticsearch is at `http://localhost:9200`. Queue settings use `RabbitMQ__...`, and search settings use `Elasticsearch__Endpoint` and `Elasticsearch__IndexName`.

Uploaded files are stored in MinIO's persistent `documents` bucket. The console is at `http://localhost:9001`, using the credentials from `.env`. Compose uses the Silo fork of MinIO. Uploads are limited to **15 MB**. PDF and DOCX support text extraction; XLSX, PPTX and TXT can be stored but currently do not support extraction.

Development startup creates the database and adds `ObjectKey`, `OcrText` and `Summary` to existing document tables. SQL scripts for existing databases are in `docs/migrations/`.

## Sprint 4 acceptance check

With Docker Desktop running and `.env` configured:

```bash
docker compose build
docker compose up -d
```

To check through the UI manually:

1. Open `http://localhost:4200` and log in with `admin` / `admin123`.
2. Upload a PDF containing the word `Hello` (for example, `HelloWorld.pdf`) with any name and description.
3. Wait a few seconds for OCR, then search for `Hello`. The uploaded document should appear.
4. Search for another word that appears only inside the PDF to verify that document content is searchable.
5. Check worker logs with `docker compose logs ocr-worker indexing-worker`.

To check retry handling, stop Elasticsearch, upload a PDF, and check that the indexing worker logs a retry. Start Elasticsearch again; the document should become searchable without another upload.

## Sprint 5 summary generation

1. Set `GEMINI_API_KEY` in `.env` using a key from [Google AI Studio](https://aistudio.google.com/api-keys). Set `GEMINI_MODEL` if you need a different model from the default `gemini-3.5-flash-lite`.
2. Run `docker compose up --build -d`, then upload a PDF containing readable text through the frontend or Swagger.
3. Check `docker compose logs genai-worker` for `Saved the summary for document`. Call `GET /api/documents/{id}` with your bearer token. The `summary` field holds the text saved in PostgreSQL and is `null` until a summary is stored. You can also query `SELECT "Id", "Summary" FROM "Documents";` in PostgreSQL.

The GenAI worker sends the OCR text to Gemini. Without a key, summary jobs stay queued until the worker is recreated with a key. The worker retries temporary failures once after five seconds and logs failures it cannot recover from.
