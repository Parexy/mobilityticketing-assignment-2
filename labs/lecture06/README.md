# Lecture 6 — Redis journey-search cache

The C# app reads journey searches from MongoDB and caches the results in Redis. Start both services from this directory using Docker Compose. The commands below use the .NET 8 SDK.

```sh
docker compose up -d mongo redis
docker compose exec -T redis redis-cli PING
docker compose exec -T mongo mongosh --quiet --file /scripts/lecture05/reset.js
```

Run the uncached C# helper:

```sh
dotnet run --project database/redis/lecture06/CacheLab -- raw morning
```

Expect only `LAB05-T-OK` and one MongoDB call. MongoDB is available at `localhost:27017`; Redis at `localhost:6379`. PostgreSQL setup is retained from the lecture 5 starter.

Run the same morning search twice to compare a cache miss and a hit. With a fresh cache, the first request reads MongoDB and the second reads Redis.

```sh
dotnet run --project database/redis/lecture06/CacheLab -- twice morning
```

The [recorded results](database/redis/lecture06/README.md) include key expiry, stale results after cancellation and a Redis outage. The [demo instructions](../../REPRODUCE.md#2-redis) show how to repeat those checks.

Stop the services:

```sh
docker compose down
```
