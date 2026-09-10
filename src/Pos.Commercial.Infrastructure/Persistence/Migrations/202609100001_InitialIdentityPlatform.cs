using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Pos.Commercial.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CommercialDbContext))]
[Migration("202609100001_InitialIdentityPlatform")]
public sealed class InitialIdentityPlatform : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE SCHEMA IF NOT EXISTS identity_access; CREATE SCHEMA IF NOT EXISTS platform;");
        migrationBuilder.Sql("""
            CREATE TABLE identity_access.customer_accounts (
                id uuid PRIMARY KEY,
                normalized_email varchar(320) NOT NULL UNIQUE,
                display_email varchar(320) NOT NULL,
                email_verified_at timestamptz NOT NULL,
                created_at timestamptz NOT NULL);
            CREATE TABLE identity_access.provider_identity_links (
                id uuid PRIMARY KEY,
                issuer varchar(512) NOT NULL,
                subject varchar(512) NOT NULL,
                account_id uuid NOT NULL REFERENCES identity_access.customer_accounts(id) ON DELETE RESTRICT,
                linked_at timestamptz NOT NULL,
                CONSTRAINT uq_provider_identity_subject UNIQUE (issuer, subject));
            CREATE TABLE identity_access.server_sessions (
                key_hash varchar(64) PRIMARY KEY,
                protected_ticket bytea NOT NULL,
                expires_at timestamptz NOT NULL,
                last_seen_at timestamptz NOT NULL,
                revoked_at timestamptz NULL);
            CREATE INDEX ix_server_sessions_expiry ON identity_access.server_sessions(expires_at);
            CREATE TABLE platform.security_events (
                event_id uuid PRIMARY KEY,
                account_id uuid NULL,
                event_type varchar(128) NOT NULL,
                correlation_id varchar(64) NOT NULL,
                occurred_at timestamptz NOT NULL);
            CREATE TABLE platform.data_protection_keys (
                friendly_name varchar(256) PRIMARY KEY,
                xml text NOT NULL);
            ALTER TABLE identity_access.customer_accounts ENABLE ROW LEVEL SECURITY;
            ALTER TABLE identity_access.customer_accounts FORCE ROW LEVEL SECURITY;
            CREATE POLICY customer_accounts_service_scope ON identity_access.customer_accounts FOR ALL USING (true) WITH CHECK (true);
            ALTER TABLE identity_access.provider_identity_links ENABLE ROW LEVEL SECURITY;
            ALTER TABLE identity_access.provider_identity_links FORCE ROW LEVEL SECURITY;
            CREATE POLICY provider_identity_links_service_scope ON identity_access.provider_identity_links FOR ALL USING (true) WITH CHECK (true);
            ALTER TABLE identity_access.server_sessions ENABLE ROW LEVEL SECURITY;
            ALTER TABLE identity_access.server_sessions FORCE ROW LEVEL SECURITY;
            CREATE POLICY server_sessions_service_scope ON identity_access.server_sessions FOR ALL USING (true) WITH CHECK (true);
            ALTER TABLE platform.security_events ENABLE ROW LEVEL SECURITY;
            ALTER TABLE platform.security_events FORCE ROW LEVEL SECURITY;
            CREATE POLICY security_events_service_scope ON platform.security_events FOR ALL USING (true) WITH CHECK (true);
            CREATE FUNCTION platform.reject_security_event_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN RAISE EXCEPTION 'platform.security_events is append-only'; END $$;
            CREATE TRIGGER security_events_append_only
                BEFORE UPDATE OR DELETE ON platform.security_events
                FOR EACH ROW EXECUTE FUNCTION platform.reject_security_event_mutation();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Commercial production migrations are forward-only.");
}
