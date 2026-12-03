# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Key Docs to Read
- `AGENTS.md` for architecture, conventions, linked-update rules, and development commands.
- `README.md` for Docker/Makefile workflows, environment variables, and MCP setup.

## Common Commands

### Backend (.NET 10)
- Build solution: `dotnet build OpenDeepWiki.sln`
- Run tests: `dotnet test tests/OpenDeepWiki.Tests/OpenDeepWiki.Tests.csproj`
- Run API: `dotnet run --project src/OpenDeepWiki/OpenDeepWiki.csproj`

### Frontend (Next.js 16)
- Install deps: `cd web && npm install`
- Dev server: `npm run dev`
- Build: `npm run build`
- Lint: `npm run lint`
- Test: `npm test`
- Prod start: `npm run start`

### Docker/Makefile
- Build all images: `make build`
- Run all services (logs): `make dev`
- Run backend only: `make dev-backend`
- Start services (detached): `make up`
- Stop services: `make down`
- Tail logs: `make logs`

## High-Level Architecture

### Solution Layout
- `OpenDeepWiki.sln` contains `src/OpenDeepWiki/*`, `src/EFCore/*`, `framework/OpenDeepWiki.Cache.*`, and `tests/OpenDeepWiki.Tests`.

### Backend (ASP.NET Core)
- API entry point: `src/OpenDeepWiki/Program.cs` (MiniApis + Minimal APIs + OpenAPI + Scalar in dev).
- Agent orchestration: `src/OpenDeepWiki/Agents/` (`AgentFactory`, Microsoft.Agents.AI).
- Models & services: `src/OpenDeepWiki/Models/` and `src/OpenDeepWiki/Services/` for request/response DTOs and domain services.

### Data Layer (EF Core)
- Entities: `src/OpenDeepWiki.Entities/` (Users, Repositories, Chat, MCP, Tools, etc.).
- Core context contract + base: `src/OpenDeepWiki.EFCore/MasterDbContext.cs` with `IContext` and shared model configuration.
- Provider contexts: `src/EFCore/OpenDeepWiki.Sqlite/SqliteDbContext.cs` and `src/EFCore/OpenDeepWiki.Postgresql/PostgresqlDbContext.cs`.

### Frontend (Next.js App Router)
- App entry/layout: `web/app/layout.tsx` with routes in `web/app/*`.
- Shared UI: `web/components/*` and hooks in `web/hooks/*`.
- API client & proxy: `web/lib/api-client.ts` and `web/app/api/[...path]/route.ts`.

## Configuration Pointers
- App settings: `src/OpenDeepWiki/appsettings.json` and `appsettings.Development.json`.
- LLM config: managed via database AI providers/system settings (`AI` section and env vars as defaults/fallback).
- Docker envs: see `README.md` and `.env.example` for required environment variables.
