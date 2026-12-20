# TinyVolt — API (ASP.NET Core 8)

The backend of **TinyVolt**, a live e-commerce store that sells a keychain power bank to customers in Saudi Arabia.

**Live store:** https://nexuvosaudi.shop
**Frontend (React):** [tinyvolt-web](https://github.com/hatem-hamdan/tinyvolt-web)

## Features

- **Orders** — cash on delivery and online payment; totals, offers and shipping are always recalculated on the server.
- **Payments** — Tuwaiq Pay integration with a verified webhook that marks orders as paid. Repeated webhook calls are handled idempotently.
- **Shipping** — Mapit / Aramex API: create shipments and labels from the admin dashboard; paid orders ship automatically; shipment status arrives through a webhook.
- **Ad tracking** — purchase and add-to-cart events sent server-side to the Snapchat Conversions API, de-duplicated with the browser pixel, with the owner's own traffic excluded.
- **Accounts** — JWT authentication, Google sign-in (OAuth 2.0), password reset, role-based admin endpoints.
- **Safety** — stock is deducted with a single conditional SQL update so two customers can never buy the last piece; duplicate order submissions return the existing order; rate limiting and CORS are configured.
- **Admin** — orders, stock, shipping, visitors and activity.

## Architecture

Three projects, one job each:

```
TinyVolt.Api          Controllers: receive requests, return responses
TinyVolt.Business     Services: rules, pricing, payments, shipping, tracking
TinyVolt.DataAccess   EF Core entities and DbContext (SQL Server)
```

Example: `POST /api/orders/cod` → `OrdersController` → `OrderService.CreateCodAsync` validates the address, checks for a duplicate order, prices the cart from the database, deducts stock and saves the order in one transaction.

## Tech

C# · ASP.NET Core 8 Web API · Entity Framework Core · SQL Server · JWT · Docker · deployed on **Render** with continuous deployment from GitHub.

## Configuration

All secrets (database connection, JWT key, Tuwaiq Pay, Mapit, Snapchat, Google) are read from environment variables on the server. The `appsettings.json` in this repository contains empty placeholders only.

## Run locally

```bash
cd TinyVolt.Api
dotnet run
```

Set the `ConnectionStrings__TinyVolt` environment variable to a SQL Server database. Swagger is available at `/swagger`.
