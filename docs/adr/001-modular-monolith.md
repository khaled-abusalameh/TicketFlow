# ADR 001: Start with a modular monolith

Status: accepted. Date: 2026-10-30.

Booking correctness needs a single transaction boundary around inventory, hold ownership and eventual order publication. Domain and Application stay independent of persistence and web concerns; Infrastructure supplies adapters. A separate worker process may consume messages without turning every module into a network service.

This keeps failures and transaction boundaries understandable. The downside is shared deployment and a shared database. Extract a service only after measured operational needs outweigh the new consistency and deployment costs.
