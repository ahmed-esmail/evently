-- =============================================================================
-- Evently Multi-Tenancy: PostgreSQL Row-Level Security (RLS) Setup Script
-- =============================================================================
-- This opt-in script adds a `tenant_id` discriminator column and enforces
-- PostgreSQL Row-Level Security across Evently's module schemas (`users`,
-- `events`, `ticketing`, `attendance`, `audit`).
--
-- Prerequisites:
--   1. Apply EF Core migrations first so all module schemas and tables exist.
--   2. Enable MultiTenancy in appsettings.json (`MultiTenancy:Enabled = true`)
--      so TenantConnectionInterceptor (EF Core) and TenantAwareDbConnectionFactory
--      (Dapper) set `app.current_tenant` on every opened connection.
--   3. Connect the application using a non-superuser role without BYPASSRLS so
--      RLS policies are enforced on every query (FORCE ROW LEVEL SECURITY also
--      enforces policies for the table owner).
--
-- Fail-Closed Guarantee:
--   Policies compare `tenant_id = NULLIF(current_setting('app.current_tenant', true), '')`.
--   When `app.current_tenant` is unset or reset to '' on a pooled connection,
--   NULLIF yields NULL, causing every row predicate to evaluate to FALSE.
-- =============================================================================

BEGIN;

-- Helper procedure to idempotently add `tenant_id`, index it, and enable/force RLS.
CREATE OR REPLACE PROCEDURE public.enable_evently_tenant_rls(
    p_schema text,
    p_table text,
    p_default_tenant text DEFAULT 'default')
LANGUAGE plpgsql
AS $$
DECLARE
    v_policy_name text := p_table || '_tenant_isolation_policy';
    v_index_name  text := 'ix_' || p_table || '_tenant_id';
BEGIN
    EXECUTE format(
        'ALTER TABLE %I.%I ADD COLUMN IF NOT EXISTS tenant_id varchar(128) NOT NULL DEFAULT %L;',
        p_schema, p_table, p_default_tenant);

    EXECUTE format(
        'CREATE INDEX IF NOT EXISTS %I ON %I.%I (tenant_id);',
        v_index_name, p_schema, p_table);

    EXECUTE format(
        'ALTER TABLE %I.%I ENABLE ROW LEVEL SECURITY;',
        p_schema, p_table);

    EXECUTE format(
        'ALTER TABLE %I.%I FORCE ROW LEVEL SECURITY;',
        p_schema, p_table);

    EXECUTE format(
        'DROP POLICY IF EXISTS %I ON %I.%I;',
        v_policy_name, p_schema, p_table);

    EXECUTE format(
        'CREATE POLICY %I ON %I.%I ' ||
        'USING (tenant_id = NULLIF(current_setting(''app.current_tenant'', true), '''')) ' ||
        'WITH CHECK (tenant_id = NULLIF(current_setting(''app.current_tenant'', true), ''''));',
        v_policy_name, p_schema, p_table);
END;
$$;

-- -----------------------------------------------------------------------------
-- 1. Users Module (`users` schema)
--    Note: `roles`, `permissions`, and `role_permissions` remain global RBAC metadata.
-- -----------------------------------------------------------------------------
CALL public.enable_evently_tenant_rls('users', 'users');

-- -----------------------------------------------------------------------------
-- 2. Events Module (`events` schema)
-- -----------------------------------------------------------------------------
CALL public.enable_evently_tenant_rls('events', 'categories');
CALL public.enable_evently_tenant_rls('events', 'events');
CALL public.enable_evently_tenant_rls('events', 'ticket_types');

-- -----------------------------------------------------------------------------
-- 3. Ticketing Module (`ticketing` schema)
-- -----------------------------------------------------------------------------
CALL public.enable_evently_tenant_rls('ticketing', 'customers');
CALL public.enable_evently_tenant_rls('ticketing', 'events');
CALL public.enable_evently_tenant_rls('ticketing', 'ticket_types');
CALL public.enable_evently_tenant_rls('ticketing', 'orders');
CALL public.enable_evently_tenant_rls('ticketing', 'order_items');
CALL public.enable_evently_tenant_rls('ticketing', 'tickets');
CALL public.enable_evently_tenant_rls('ticketing', 'payments');

-- -----------------------------------------------------------------------------
-- 4. Attendance Module (`attendance` schema)
-- -----------------------------------------------------------------------------
CALL public.enable_evently_tenant_rls('attendance', 'attendees');
CALL public.enable_evently_tenant_rls('attendance', 'events');
CALL public.enable_evently_tenant_rls('attendance', 'tickets');
CALL public.enable_evently_tenant_rls('attendance', 'event_statistics');

-- -----------------------------------------------------------------------------
-- 5. Audit Module (`audit` schema)
-- -----------------------------------------------------------------------------
CALL public.enable_evently_tenant_rls('audit', 'stored_events');
CALL public.enable_evently_tenant_rls('audit', 'audit_entries');
CALL public.enable_evently_tenant_rls('audit', 'entity_timelines');

-- Clean up temporary helper procedure.
DROP PROCEDURE public.enable_evently_tenant_rls(text, text, text);

COMMIT;

-- =============================================================================
-- Quick Verification Example (run as a non-superuser role):
--   SELECT set_config('app.current_tenant', 'tenant-alpha', false);
--   SELECT id, title, tenant_id FROM events.events;
--
--   SELECT set_config('app.current_tenant', '', false);
--   SELECT id, title, tenant_id FROM events.events; -- returns 0 rows (fail-closed)
-- =============================================================================
