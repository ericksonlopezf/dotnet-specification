# SPEC006: Domain specification defined outside Domain layer

| Property | Value |
|---|---|
| **Rule ID** | `SPEC006` |
| **Category** | `Specification` |
| **Severity** | `Info` |
| **Enabled by default** | `false` |

## Cause

A `Specification<T>` subclass is declared in a namespace containing an infrastructure segment (`Infrastructure`, `Persistence`, `Repository`, `Repositories`, `EntityFramework`, `EntityFrameworkCore`, `EfCore`, `Dapper`, `MongoDB`, `Data`, `DataAccess`).

## Rule Description

Domain specifications encapsulate pure domain rules and belong in the Domain layer so they can be reused across in-memory domain validation, application handlers, and multiple persistence adapters without coupling to infrastructure projects.

## How to Fix Violations

Move the `Specification<T>` class into a Domain project/namespace (for example, `MyApp.Domain.Specifications`).
