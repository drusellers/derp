# DERP.IAM

Identity and Access Management module for DERP.

## Purpose

`DERP.IAM` owns identity data and authentication-facing persistence. Other modules should not reference this project unless they are implementing IAM behavior. Shared identity context lives in `DERP.Abstractions`.

## Model

- `User` - the person acting in DERP.
- `Identity` - an authentication method for a user.

A user can have many identities. The initial implementation supports a local DERP-managed identity provider using `IdentityProviders.Local`. Future providers such as Microsoft Entra ID can be represented by adding identities with a different `Provider` and provider-specific `Subject`.

## Database

IAM data uses the PostgreSQL schema `IAM`.

Initial tables:

- `IAM.users`
- `IAM.identities`

## Migrations

Initial deployment migrations live in `DERP.Migrations`, with history in `"IAM"."__EFMigrationsHistory"`. See [database migrations](../../../docs/database-migrations.md) for the shared runner and review SQL.

## Authentication foundation

`IamAuthentication` owns one-time bootstrap, framework password verification/rehashing and durable revocable sessions in `IAM.authentication_bootstrap` and `IAM.authentication_sessions`. Only session-reference hashes are stored; the bootstrap record is protected against mutation/deletion by deployment guards. The host owns locality, TLS, CSRF, cookie/Data Protection, rate limits and verified request-identity mapping. There is no HTTP dependency in IAM and no resource permission redesign. See [authentication](../../../docs/authentication.md) for lifecycle, errors, deployment and supported boundaries.

## Local identity store

`ILocalIdentityStore` creates users with local identities and can look up local identities by subject/user name. It stores password hashes but does not define password hashing policy; callers must provide an already-hashed password value.
