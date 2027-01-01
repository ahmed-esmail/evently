# ADR 0016: Ticket Reservations, Decoupled Payment Orchestration, and Reconciliation

## Status
Accepted

## Date
2027-01-01

## Context
Previously, `CreateOrderCommandHandler` acquired pessimistic PostgreSQL row locks (`FOR UPDATE`) on `ticketing.ticket_types` and invoked `IPaymentService.ChargeAsync` **inside the open database transaction**. Under real-world payment gateway latencies, timeouts, or crashes:
- Holding PostgreSQL row locks across external network I/O causes severe lock contention and connection pool exhaustion during high-demand ticket drops.
- A local persistence failure after a successful external payment charge risked silently charging a customer without creating an order or refunding the charge.
- Users had no explicit hold/reservation lifecycle with configurable expiration to guarantee inventory while completing checkout.

## Decision
1. **Dedicated `TicketReservation` Aggregate (`ticketing.ticket_reservations`, `ticketing.ticket_reservation_items`)**:
   - Explicit state machine enforced via `Result`-returning domain methods: `Active -> PaymentPending -> Confirmed`, with guarded terminal compensation states `Expired`, `Released`, and `Failed`.
   - Configurable expiration and cleanup cadence via `Ticketing:Reservations` (`ReservationOptions`).
   - Expose REST endpoints `POST /reservations`, `GET /reservations/{id}`, `POST /reservations/{id}/confirm`, and `DELETE /reservations/{id}`, while keeping `POST /orders` fully backward-compatible by delegating to the reservation orchestration pipeline.
2. **Three-Phase Decoupled Payment Orchestration**:
   - **Phase 1 (Short DB Transaction)**: Lock involved events (`FOR SHARE`) and ticket types (`FOR UPDATE NOWAIT`, batched in deterministic ID order, mapping PostgreSQL `55P03` to HTTP `409 Conflict` `TicketTypes.InventoryContested`), verify stock and non-cancellation, deduct `AvailableQuantity`, persist the reservation, and transition to `PaymentPending`.
   - **Phase 2 (No DB Transaction / Zero Locks Held)**: Call `IPaymentService.ChargeAsync` outside any database transaction, catching timeouts and gateway failures cleanly.
   - **Phase 3 (Short DB Transaction or Compensation)**: On gateway success, re-lock the reservation and verify neither expiration nor event cancellation occurred during payment; create the `Order` and `Payment` and mark the reservation `Confirmed`. On gateway failure/timeout, transition the reservation to `Failed` and restore inventory via `TicketType.Release`.
3. **Automatic Expiration & Payment Reconciliation**:
   - `ReleaseExpiredReservationsJob` (Quartz) reclaims expired `Active` and stale `PaymentPending` reservations in bounded `FOR UPDATE SKIP LOCKED` batches and restores ticket inventory.
   - When an external payment succeeds but local confirmation fails (due to race expiration, concurrent event cancellation, or DB commit failure), `ConfirmReservationCommandHandler` attempts an immediate compensating refund and records a durable `PaymentReconciliation` entry (`ticketing.payment_reconciliations`). `ReconcilePaymentsJob` and `/operations/payments/reconciliations` retry pending refunds until resolved.

## Consequences
- **Positive**: External payment latency never holds PostgreSQL row locks; high-contention drops return typed `409 Conflict` errors instead of deadlocks or 500s; abandoned checkouts return inventory automatically; orphaned external charges are compensated and auditable.
- **Trade-offs**: Checkout now performs two short database transactions instead of one, and deployments must apply the `Add_Reservations_Reconciliations_And_Indexes` migration in the `ticketing` schema.
