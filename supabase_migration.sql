CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'banking') THEN
            CREATE SCHEMA banking;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE TABLE banking.accounts (
        "Id" uuid NOT NULL,
        "OwnerId" uuid,
        "Iban" character varying(29),
        "Kind" character varying(32) NOT NULL,
        "BalanceMinorUnits" bigint NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_accounts" PRIMARY KEY ("Id"),
        CONSTRAINT ck_account_balance CHECK ("Kind" = 'SandboxClearing' OR "BalanceMinorUnits" >= 0),
        CONSTRAINT ck_account_owner CHECK (("Kind" = 'Customer' AND "OwnerId" IS NOT NULL AND "Iban" IS NOT NULL) OR ("Kind" IN ('SandboxClearing', 'FeeRevenue') AND "OwnerId" IS NULL AND "Iban" IS NULL))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE TABLE banking.cards (
        "Id" uuid NOT NULL,
        "AccountId" uuid NOT NULL,
        "Last4" character varying(4) NOT NULL,
        "ProtectedData" character varying(2048) NOT NULL,
        "Fingerprint" character varying(64) NOT NULL,
        "ExpiryMonth" integer NOT NULL,
        "ExpiryYear" integer NOT NULL,
        "Status" character varying(16) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "LastSecretsViewedAt" timestamp with time zone,
        CONSTRAINT "PK_cards" PRIMARY KEY ("Id"),
        CONSTRAINT ck_card_last4 CHECK ("Last4" ~ '^[0-9]{4}$'),
        CONSTRAINT ck_card_status CHECK ("Status" IN ('Active', 'Blocked', 'Closed')),
        CONSTRAINT "FK_cards_accounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE TABLE banking.transactions (
        "Id" uuid NOT NULL,
        "InitiatorId" uuid NOT NULL,
        "IdempotencyKey" uuid NOT NULL,
        "RequestFingerprint" character varying(64) NOT NULL,
        "Kind" character varying(32) NOT NULL,
        "Status" character varying(16) NOT NULL,
        "SourceAccountId" uuid NOT NULL,
        "DestinationAccountId" uuid,
        "DestinationIban" character varying(29),
        "AmountMinorUnits" bigint NOT NULL,
        "FeeMinorUnits" bigint NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "FinishedAt" timestamp with time zone,
        "FailureCode" character varying(100),
        CONSTRAINT "PK_transactions" PRIMARY KEY ("Id"),
        CONSTRAINT ck_transaction_amount CHECK ("AmountMinorUnits" > 0 AND "FeeMinorUnits" >= 0),
        CONSTRAINT ck_transaction_status CHECK ("Status" IN ('Pending', 'Completed', 'Rejected')),
        CONSTRAINT "FK_transactions_accounts_DestinationAccountId" FOREIGN KEY ("DestinationAccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_transactions_accounts_SourceAccountId" FOREIGN KEY ("SourceAccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE TABLE banking.entries (
        "Id" uuid NOT NULL,
        "TransactionId" uuid NOT NULL,
        "AccountId" uuid NOT NULL,
        "AmountMinorUnits" bigint NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_entries" PRIMARY KEY ("Id"),
        CONSTRAINT ck_entry_nonzero CHECK ("AmountMinorUnits" <> 0),
        CONSTRAINT "FK_entries_accounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_entries_transactions_TransactionId" FOREIGN KEY ("TransactionId") REFERENCES banking.transactions ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000001', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', NULL, 'SandboxClearing', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000002', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', NULL, 'FeeRevenue', NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE UNIQUE INDEX "IX_accounts_Iban" ON banking.accounts ("Iban");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_accounts_OwnerId" ON banking.accounts ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_cards_AccountId" ON banking.cards ("AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE UNIQUE INDEX "IX_cards_Fingerprint" ON banking.cards ("Fingerprint");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_entries_AccountId" ON banking.entries ("AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE UNIQUE INDEX "IX_entries_TransactionId_AccountId" ON banking.entries ("TransactionId", "AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_transactions_DestinationAccountId" ON banking.transactions ("DestinationAccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_transactions_InitiatorId_CreatedAt" ON banking.transactions ("InitiatorId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE UNIQUE INDEX "IX_transactions_InitiatorId_IdempotencyKey" ON banking.transactions ("InitiatorId", "IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE INDEX "IX_transactions_SourceAccountId" ON banking.transactions ("SourceAccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    CREATE FUNCTION banking.reject_ledger_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        RAISE EXCEPTION 'Ledger entries are immutable';
    END $$;
    CREATE TRIGGER immutable_entries BEFORE UPDATE OR DELETE ON banking.entries
        FOR EACH ROW EXECUTE FUNCTION banking.reject_ledger_rewrite();

    CREATE FUNCTION banking.guard_transaction_history() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Transaction history cannot be deleted'; END IF;
        IF OLD."Status" <> 'Pending' AND NEW IS DISTINCT FROM OLD THEN
            RAISE EXCEPTION 'Finalized transactions are immutable';
        END IF;
        RETURN NEW;
    END $$;
    CREATE TRIGGER immutable_transactions BEFORE UPDATE OR DELETE ON banking.transactions
        FOR EACH ROW EXECUTE FUNCTION banking.guard_transaction_history();

    CREATE FUNCTION banking.check_transaction_integrity() RETURNS trigger LANGUAGE plpgsql AS $$
    DECLARE operation_id uuid; operation_status text; total numeric; entry_count bigint;
    BEGIN
        IF TG_TABLE_NAME = 'entries' THEN operation_id := NEW."TransactionId";
        ELSE operation_id := NEW."Id"; END IF;
        SELECT "Status" INTO operation_status FROM banking.transactions WHERE "Id" = operation_id;
        SELECT COALESCE(SUM("AmountMinorUnits"), 0), COUNT(*) INTO total, entry_count
            FROM banking.entries WHERE "TransactionId" = operation_id;
        IF operation_status = 'Completed' THEN
            IF total <> 0 OR entry_count < 2 THEN RAISE EXCEPTION 'Unbalanced transaction'; END IF;
        ELSIF entry_count <> 0 THEN RAISE EXCEPTION 'Only completed transactions may have postings';
        END IF;
        RETURN NULL;
    END $$;
    CREATE CONSTRAINT TRIGGER balanced_transaction AFTER INSERT OR UPDATE ON banking.transactions
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION banking.check_transaction_integrity();
    CREATE CONSTRAINT TRIGGER balanced_entries AFTER INSERT ON banking.entries
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION banking.check_transaction_integrity();

    CREATE FUNCTION banking.check_account_integrity() RETURNS trigger LANGUAGE plpgsql AS $$
    DECLARE account_id uuid; balance bigint; posted numeric;
    BEGIN
        IF TG_TABLE_NAME = 'entries' THEN account_id := NEW."AccountId";
        ELSE account_id := NEW."Id"; END IF;
        SELECT "BalanceMinorUnits" INTO balance FROM banking.accounts WHERE "Id" = account_id;
        SELECT COALESCE(SUM("AmountMinorUnits"), 0) INTO posted FROM banking.entries WHERE "AccountId" = account_id;
        IF balance <> posted THEN RAISE EXCEPTION 'Balance does not match journal'; END IF;
        RETURN NULL;
    END $$;
    CREATE CONSTRAINT TRIGGER account_matches_journal AFTER INSERT OR UPDATE ON banking.accounts
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION banking.check_account_integrity();
    CREATE CONSTRAINT TRIGGER posting_matches_balance AFTER INSERT ON banking.entries
        DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION banking.check_account_integrity();

    ALTER TABLE banking.accounts ENABLE ROW LEVEL SECURITY;
    ALTER TABLE banking.cards ENABLE ROW LEVEL SECURITY;
    ALTER TABLE banking.transactions ENABLE ROW LEVEL SECURITY;
    ALTER TABLE banking.entries ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON SCHEMA banking FROM PUBLIC;
    REVOKE ALL ON ALL TABLES IN SCHEMA banking FROM PUBLIC;
    DO $$ DECLARE client_role text;
    BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
                EXECUTE format('REVOKE ALL ON SCHEMA banking FROM %I', client_role);
                EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA banking FROM %I', client_role);
            END IF;
        END LOOP;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261025110524_InitialBanking') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261025110524_InitialBanking', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    SET CONSTRAINTS ALL IMMEDIATE; SET CONSTRAINTS ALL DEFERRED;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.entries DROP CONSTRAINT "FK_entries_accounts_AccountId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    DROP INDEX banking."IX_entries_AccountId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.accounts DROP CONSTRAINT ck_account_owner;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "CashbackMinorUnits" bigint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "CurrencyCode" character varying(3) NOT NULL DEFAULT 'UAH';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "DestinationCurrency" character varying(3);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "ExchangeRate" numeric(28,12);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "GoalId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "RateDate" date;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "ReceivedMinorUnits" bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "SavedMinorUnits" bigint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.transactions ADD "SavingsSkipReason" character varying(100);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.entries ADD "CurrencyCode" character varying(3) NOT NULL DEFAULT 'UAH';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.accounts ADD "CurrencyCode" character varying(3) NOT NULL DEFAULT 'UAH';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.accounts ADD CONSTRAINT "AK_accounts_Id_CurrencyCode" UNIQUE ("Id", "CurrencyCode");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE TABLE banking.exchange_quotes (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "SourceAccountId" uuid NOT NULL,
        "DestinationAccountId" uuid NOT NULL,
        "SourceCurrency" character varying(3) NOT NULL,
        "DestinationCurrency" character varying(3) NOT NULL,
        "AmountMinorUnits" bigint NOT NULL,
        "ReceivedMinorUnits" bigint NOT NULL,
        "Rate" numeric(28,12) NOT NULL,
        "RateDate" date NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "TransactionId" uuid,
        CONSTRAINT "PK_exchange_quotes" PRIMARY KEY ("Id"),
        CONSTRAINT ck_exchange_quote CHECK ("AmountMinorUnits" > 0 AND "ReceivedMinorUnits" > 0 AND "Rate" > 0 AND "SourceCurrency" <> "DestinationCurrency"),
        CONSTRAINT "FK_exchange_quotes_accounts_DestinationAccountId" FOREIGN KEY ("DestinationAccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_exchange_quotes_accounts_SourceAccountId" FOREIGN KEY ("SourceAccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_exchange_quotes_transactions_TransactionId" FOREIGN KEY ("TransactionId") REFERENCES banking.transactions ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE TABLE banking.goals (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "AccountId" uuid NOT NULL,
        "FundingAccountId" uuid NOT NULL,
        "Name" character varying(100) NOT NULL,
        "TargetMinorUnits" bigint NOT NULL,
        "Deadline" date,
        "Mode" character varying(16) NOT NULL,
        "Percentage" numeric(5,2) NOT NULL,
        "RoundUpStep" integer NOT NULL,
        "Archived" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_goals" PRIMARY KEY ("Id"),
        CONSTRAINT ck_goal_settings CHECK ("TargetMinorUnits" > 0 AND "Percentage" BETWEEN 0 AND 100 AND "RoundUpStep" IN (1,5,10,50,100) AND "Mode" IN ('Off','Percentage','RoundUp') AND ("Mode" <> 'Percentage' OR "Percentage" > 0)),
        CONSTRAINT "FK_goals_accounts_AccountId" FOREIGN KEY ("AccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_goals_accounts_FundingAccountId" FOREIGN KEY ("FundingAccountId") REFERENCES banking.accounts ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000003', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'UAH', NULL, 'SandboxMerchant', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000011', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'USD', NULL, 'SandboxClearing', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000012', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'USD', NULL, 'FeeRevenue', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000013', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'USD', NULL, 'SandboxMerchant', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000021', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'EUR', NULL, 'SandboxClearing', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000022', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'EUR', NULL, 'FeeRevenue', NULL);
    INSERT INTO banking.accounts ("Id", "BalanceMinorUnits", "CreatedAt", "CurrencyCode", "Iban", "Kind", "OwnerId")
    VALUES ('00000000-0000-0000-0000-000000000023', 0, TIMESTAMPTZ '1970-01-01T00:00:00+00:00', 'EUR', NULL, 'SandboxMerchant', NULL);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    SET CONSTRAINTS ALL IMMEDIATE; SET CONSTRAINTS ALL DEFERRED;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_entries_AccountId_CurrencyCode" ON banking.entries ("AccountId", "CurrencyCode");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.accounts ADD CONSTRAINT ck_account_currency CHECK ("CurrencyCode" IN ('UAH', 'USD', 'EUR'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.accounts ADD CONSTRAINT ck_account_owner CHECK (("Kind" = 'Customer' AND "OwnerId" IS NOT NULL AND "Iban" IS NOT NULL) OR ("Kind" = 'Savings' AND "OwnerId" IS NOT NULL AND "Iban" IS NULL) OR ("Kind" IN ('SandboxClearing', 'FeeRevenue', 'SandboxMerchant') AND "OwnerId" IS NULL AND "Iban" IS NULL));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_exchange_quotes_DestinationAccountId" ON banking.exchange_quotes ("DestinationAccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_exchange_quotes_OwnerId" ON banking.exchange_quotes ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_exchange_quotes_SourceAccountId" ON banking.exchange_quotes ("SourceAccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_exchange_quotes_TransactionId" ON banking.exchange_quotes ("TransactionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE UNIQUE INDEX "IX_goals_AccountId" ON banking.goals ("AccountId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE UNIQUE INDEX "IX_goals_FundingAccountId" ON banking.goals ("FundingAccountId") WHERE "Mode" <> 'Off' AND NOT "Archived";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE INDEX "IX_goals_OwnerId" ON banking.goals ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    ALTER TABLE banking.entries ADD CONSTRAINT "FK_entries_accounts_AccountId_CurrencyCode" FOREIGN KEY ("AccountId", "CurrencyCode") REFERENCES banking.accounts ("Id", "CurrencyCode") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    CREATE OR REPLACE FUNCTION banking.check_transaction_integrity() RETURNS trigger LANGUAGE plpgsql AS $$
    DECLARE operation_id uuid; operation_status text; entry_count bigint;
    BEGIN
        IF TG_TABLE_NAME = 'entries' THEN operation_id := NEW."TransactionId";
        ELSE operation_id := NEW."Id"; END IF;
        SELECT "Status" INTO operation_status FROM banking.transactions WHERE "Id" = operation_id;
        SELECT COUNT(*) INTO entry_count FROM banking.entries WHERE "TransactionId" = operation_id;
        IF operation_status = 'Completed' THEN
            IF entry_count < 2 OR EXISTS (
                SELECT 1 FROM banking.entries WHERE "TransactionId" = operation_id
                GROUP BY "CurrencyCode" HAVING SUM("AmountMinorUnits"::numeric) <> 0 OR COUNT(*) < 2
            ) THEN RAISE EXCEPTION 'Unbalanced transaction currency'; END IF;
            IF EXISTS (
                SELECT 1 FROM banking.transactions t JOIN banking.accounts a ON a."Id" = t."SourceAccountId"
                WHERE t."Id" = operation_id AND t."CurrencyCode" <> a."CurrencyCode"
            ) THEN RAISE EXCEPTION 'Transaction source currency mismatch'; END IF;
        ELSIF entry_count <> 0 THEN RAISE EXCEPTION 'Only completed transactions may have postings'; END IF;
        RETURN NULL;
    END $$;

    CREATE FUNCTION banking.guard_account_identity() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF NEW."Id" IS DISTINCT FROM OLD."Id" OR NEW."OwnerId" IS DISTINCT FROM OLD."OwnerId"
            OR NEW."CurrencyCode" <> OLD."CurrencyCode" OR NEW."Kind" <> OLD."Kind"
            OR NEW."Iban" IS DISTINCT FROM OLD."Iban" THEN
            RAISE EXCEPTION 'Account identity is immutable';
        END IF;
        RETURN NEW;
    END $$;
    CREATE TRIGGER immutable_account_identity BEFORE UPDATE ON banking.accounts
        FOR EACH ROW EXECUTE FUNCTION banking.guard_account_identity();

    CREATE FUNCTION banking.guard_goal_accounts() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF NOT EXISTS (
            SELECT 1 FROM banking.accounts s JOIN banking.accounts f ON f."Id" = NEW."FundingAccountId"
            WHERE s."Id" = NEW."AccountId" AND s."Kind" = 'Savings' AND f."Kind" = 'Customer'
                AND s."OwnerId" = NEW."OwnerId" AND f."OwnerId" = NEW."OwnerId"
                AND s."CurrencyCode" = f."CurrencyCode"
        ) THEN RAISE EXCEPTION 'Invalid goal accounts'; END IF;
        RETURN NEW;
    END $$;
    CREATE TRIGGER validate_goal_accounts BEFORE INSERT OR UPDATE ON banking.goals
        FOR EACH ROW EXECUTE FUNCTION banking.guard_goal_accounts();

    ALTER TABLE banking.goals ENABLE ROW LEVEL SECURITY;
    ALTER TABLE banking.exchange_quotes ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON banking.goals, banking.exchange_quotes FROM PUBLIC;
    DO $$ DECLARE client_role text;
    BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon', 'authenticated'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
                EXECUTE format('REVOKE ALL ON banking.goals, banking.exchange_quotes FROM %I', client_role);
            END IF;
        END LOOP;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101120536_FinanceAndSavings') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261101120536_FinanceAndSavings', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
        IF NOT EXISTS(SELECT 1 FROM pg_namespace WHERE nspname = 'kyc') THEN
            CREATE SCHEMA kyc;
        END IF;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE TABLE kyc.verifications (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "ExternalUserId" character varying(64) NOT NULL,
        "LevelName" character varying(100) NOT NULL,
        "Sandbox" boolean NOT NULL,
        "ApplicantId" character varying(100),
        "ReviewId" character varying(100),
        "Status" character varying(32) NOT NULL,
        "FailureCode" character varying(100),
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        "VerifiedAt" timestamp with time zone,
        CONSTRAINT "PK_verifications" PRIMARY KEY ("Id"),
        CONSTRAINT "AK_verifications_Id_OwnerId" UNIQUE ("Id", "OwnerId"),
        CONSTRAINT ck_kyc_status CHECK ("Status" IN ('NotStarted','InProgress','PendingReview','NeedsResubmission','Rejected','Verified')),
        CONSTRAINT ck_kyc_verified CHECK (("Status" = 'Verified') = ("VerifiedAt" IS NOT NULL))
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE TABLE kyc.webhook_receipts (
        "Digest" character varying(64) NOT NULL,
        "OwnerId" uuid NOT NULL,
        "ReceivedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_webhook_receipts" PRIMARY KEY ("Digest")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE TABLE kyc.review_events (
        "Id" uuid NOT NULL,
        "VerificationId" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "PreviousStatus" character varying(32) NOT NULL,
        "Status" character varying(32) NOT NULL,
        "FailureCode" character varying(100),
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_review_events" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_review_events_verifications_VerificationId_OwnerId" FOREIGN KEY ("VerificationId", "OwnerId") REFERENCES kyc.verifications ("Id", "OwnerId") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE INDEX "IX_review_events_OwnerId_CreatedAt" ON kyc.review_events ("OwnerId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE INDEX "IX_review_events_VerificationId_OwnerId" ON kyc.review_events ("VerificationId", "OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE UNIQUE INDEX "IX_verifications_ApplicantId" ON kyc.verifications ("ApplicantId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE UNIQUE INDEX "IX_verifications_ExternalUserId" ON kyc.verifications ("ExternalUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE UNIQUE INDEX "IX_verifications_OwnerId" ON kyc.verifications ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    CREATE INDEX "IX_webhook_receipts_OwnerId_ReceivedAt" ON kyc.webhook_receipts ("OwnerId", "ReceivedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    ALTER TABLE kyc.verifications ENABLE ROW LEVEL SECURITY;
    ALTER TABLE kyc.review_events ENABLE ROW LEVEL SECURITY;
    ALTER TABLE kyc.webhook_receipts ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON SCHEMA kyc FROM PUBLIC;
    REVOKE ALL ON ALL TABLES IN SCHEMA kyc FROM PUBLIC;
    DO $$ DECLARE client_role text;
    BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
                EXECUTE format('REVOKE ALL ON SCHEMA kyc FROM %I', client_role);
                EXECUTE format('REVOKE ALL ON ALL TABLES IN SCHEMA kyc FROM %I', client_role);
            END IF;
        END LOOP;
    END $$;
    CREATE FUNCTION kyc.guard_verification_identity() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Verification history cannot be deleted'; END IF;
        IF NEW."Id" <> OLD."Id" OR NEW."OwnerId" <> OLD."OwnerId" OR NEW."ExternalUserId" <> OLD."ExternalUserId"
            OR NEW."LevelName" <> OLD."LevelName" OR NEW."Sandbox" <> OLD."Sandbox"
            OR OLD."ApplicantId" IS NOT NULL AND NEW."ApplicantId" IS DISTINCT FROM OLD."ApplicantId" THEN
            RAISE EXCEPTION 'Verification identity is immutable';
        END IF;
        RETURN NEW;
    END $$;
    CREATE TRIGGER immutable_verification_identity BEFORE UPDATE OR DELETE ON kyc.verifications
        FOR EACH ROW EXECUTE FUNCTION kyc.guard_verification_identity();
    CREATE FUNCTION kyc.reject_history_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN RAISE EXCEPTION 'Verification history is immutable'; END $$;
    CREATE TRIGGER immutable_reviews BEFORE UPDATE OR DELETE ON kyc.review_events
        FOR EACH ROW EXECUTE FUNCTION kyc.reject_history_rewrite();
    CREATE TRIGGER immutable_receipts BEFORE UPDATE OR DELETE ON kyc.webhook_receipts
        FOR EACH ROW EXECUTE FUNCTION kyc.reject_history_rewrite();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101125930_KycVerification') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261101125930_KycVerification', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    SET CONSTRAINTS ALL IMMEDIATE; SET CONSTRAINTS ALL DEFERRED;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    DROP INDEX kyc."IX_verifications_ApplicantId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    DROP INDEX kyc."IX_verifications_ExternalUserId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    DROP INDEX kyc."IX_verifications_OwnerId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications DROP CONSTRAINT ck_kyc_status;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications RENAME COLUMN "ReviewId" TO "DecisionReference";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications RENAME COLUMN "LevelName" TO "ConfigurationId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications RENAME COLUMN "ApplicantId" TO "ProviderSessionId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications ADD "AttemptNumber" integer NOT NULL DEFAULT 1;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications ADD "ProviderName" character varying(32) NOT NULL DEFAULT 'Sumsub';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    CREATE INDEX "IX_verifications_ExternalUserId" ON kyc.verifications ("ExternalUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    CREATE UNIQUE INDEX "IX_verifications_OwnerId_ProviderName_AttemptNumber" ON kyc.verifications ("OwnerId", "ProviderName", "AttemptNumber");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    CREATE UNIQUE INDEX "IX_verifications_ProviderName_ProviderSessionId" ON kyc.verifications ("ProviderName", "ProviderSessionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    ALTER TABLE kyc.verifications ADD CONSTRAINT ck_kyc_status CHECK ("Status" IN ('NotStarted','InProgress','PendingReview','NeedsResubmission','Rejected','Verified','Expired'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    CREATE OR REPLACE FUNCTION kyc.guard_verification_identity() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN
        IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'Verification history cannot be deleted'; END IF;
        IF NEW."Id" <> OLD."Id" OR NEW."OwnerId" <> OLD."OwnerId" OR NEW."ExternalUserId" <> OLD."ExternalUserId"
            OR NEW."ConfigurationId" <> OLD."ConfigurationId" OR NEW."Sandbox" <> OLD."Sandbox"
            OR NEW."ProviderName" <> OLD."ProviderName" OR NEW."AttemptNumber" <> OLD."AttemptNumber"
            OR OLD."ProviderSessionId" IS NOT NULL AND NEW."ProviderSessionId" IS DISTINCT FROM OLD."ProviderSessionId" THEN
            RAISE EXCEPTION 'Verification identity is immutable';
        END IF;
        RETURN NEW;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261101134025_DiditSessions') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261101134025_DiditSessions', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "AdminFrozen" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "CashWithdrawals" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "ContactlessPayments" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "MonthlyLimitMinorUnits" bigint NOT NULL DEFAULT 1000000000000;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "OnlinePayments" boolean NOT NULL DEFAULT TRUE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "SpendingMonth" integer NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.cards ADD "SpentMinorUnits" bigint NOT NULL DEFAULT 0;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    ALTER TABLE banking.accounts ADD "Blocked" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.admin_audit (
        "Id" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "TargetId" uuid NOT NULL,
        "IdempotencyKey" uuid NOT NULL,
        "Action" character varying(40) NOT NULL,
        "Reason" character varying(1000) NOT NULL,
        "Fingerprint" character varying(64) NOT NULL,
        "TransactionId" uuid,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_admin_audit" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_admin_audit_transactions_TransactionId" FOREIGN KEY ("TransactionId") REFERENCES banking.transactions ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.client_controls (
        "Id" uuid NOT NULL,
        "Blocked" boolean NOT NULL,
        "CardsFrozen" boolean NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_client_controls" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.notifications (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "Title" character varying(120) NOT NULL,
        "Body" character varying(2000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_notifications" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.profile_settings (
        "Id" uuid NOT NULL,
        "Phone" character varying(16) NOT NULL,
        "DefaultCurrency" character varying(3) NOT NULL,
        "TransactionNotifications" boolean NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_profile_settings" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.saved_recipients (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "Name" character varying(100) NOT NULL,
        "Iban" character varying(29) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_saved_recipients" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.support_requests (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "Subject" character varying(120) NOT NULL,
        "Kind" character varying(16) NOT NULL,
        "Status" character varying(16) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_support_requests" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE kyc.manual_reviews (
        "Id" uuid NOT NULL,
        "VerificationId" uuid NOT NULL,
        "ActorId" uuid NOT NULL,
        "AuditId" uuid NOT NULL,
        "Approved" boolean NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_manual_reviews" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_manual_reviews_admin_audit_AuditId" FOREIGN KEY ("AuditId") REFERENCES banking.admin_audit ("Id") ON DELETE RESTRICT,
        CONSTRAINT "FK_manual_reviews_verifications_VerificationId" FOREIGN KEY ("VerificationId") REFERENCES kyc.verifications ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.notification_receipts (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "NotificationId" uuid NOT NULL,
        "ReadAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_notification_receipts" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_notification_receipts_notifications_NotificationId" FOREIGN KEY ("NotificationId") REFERENCES banking.notifications ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE TABLE banking.support_messages (
        "Id" uuid NOT NULL,
        "RequestId" uuid NOT NULL,
        "AuthorId" uuid NOT NULL,
        "IsStaff" boolean NOT NULL,
        "Body" character varying(4000) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_support_messages" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_support_messages_support_requests_RequestId" FOREIGN KEY ("RequestId") REFERENCES banking.support_requests ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000001';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000002';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000003';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000011';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000012';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000013';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000021';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000022';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.accounts SET "Blocked" = FALSE
    WHERE "Id" = '00000000-0000-0000-0000-000000000023';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE UNIQUE INDEX "IX_admin_audit_ActorId_IdempotencyKey" ON banking.admin_audit ("ActorId", "IdempotencyKey");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_admin_audit_TargetId_CreatedAt_Id" ON banking.admin_audit ("TargetId", "CreatedAt", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_admin_audit_TransactionId" ON banking.admin_audit ("TransactionId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE UNIQUE INDEX "IX_manual_reviews_AuditId" ON kyc.manual_reviews ("AuditId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_manual_reviews_VerificationId_CreatedAt_Id" ON kyc.manual_reviews ("VerificationId", "CreatedAt", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_notification_receipts_NotificationId" ON banking.notification_receipts ("NotificationId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE UNIQUE INDEX "IX_notification_receipts_OwnerId_NotificationId" ON banking.notification_receipts ("OwnerId", "NotificationId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_notifications_OwnerId_CreatedAt_Id" ON banking.notifications ("OwnerId", "CreatedAt", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE UNIQUE INDEX "IX_saved_recipients_OwnerId_Iban" ON banking.saved_recipients ("OwnerId", "Iban");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_support_messages_RequestId_CreatedAt_Id" ON banking.support_messages ("RequestId", "CreatedAt", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_support_requests_OwnerId_Status_UpdatedAt" ON banking.support_requests ("OwnerId", "Status", "UpdatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    CREATE INDEX "IX_support_requests_Status_UpdatedAt" ON banking.support_requests ("Status", "UpdatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    UPDATE banking.cards AS c SET
        "SpendingMonth" = EXTRACT(YEAR FROM CURRENT_TIMESTAMP AT TIME ZONE 'UTC')::int * 100
            + EXTRACT(MONTH FROM CURRENT_TIMESTAMP AT TIME ZONE 'UTC')::int,
        "SpentMinorUnits" = LEAST(COALESCE((
            SELECT SUM(t."AmountMinorUnits") FROM banking.transactions AS t
            WHERE t."SourceAccountId" = c."AccountId" AND t."Kind" = 'Purchase' AND t."Status" = 'Completed'
                AND t."CreatedAt" >= date_trunc('month', CURRENT_TIMESTAMP AT TIME ZONE 'UTC') AT TIME ZONE 'UTC'
                AND t."CreatedAt" < (date_trunc('month', CURRENT_TIMESTAMP AT TIME ZONE 'UTC') + INTERVAL '1 month') AT TIME ZONE 'UTC'
        ), 0), 9223372036854775807)::bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    DO $$ DECLARE table_name text; client_role text;
    BEGIN
        FOREACH table_name IN ARRAY ARRAY['profile_settings','saved_recipients','support_requests','support_messages','notifications','notification_receipts','admin_audit','client_controls'] LOOP
            EXECUTE format('ALTER TABLE banking.%I ENABLE ROW LEVEL SECURITY',table_name);
            EXECUTE format('REVOKE ALL ON banking.%I FROM PUBLIC',table_name);
            FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
                IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname=client_role) THEN
                    EXECUTE format('REVOKE ALL ON banking.%I FROM %I',table_name,client_role);
                END IF;
            END LOOP;
        END LOOP;
    END $$;
    ALTER TABLE kyc.manual_reviews ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON kyc.manual_reviews FROM PUBLIC;
    DO $$ DECLARE client_role text; BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
            IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname=client_role) THEN
                EXECUTE format('REVOKE ALL ON kyc.manual_reviews FROM %I',client_role);
            END IF;
        END LOOP;
    END $$;
    CREATE FUNCTION banking.reject_admin_history_rewrite() RETURNS trigger LANGUAGE plpgsql AS $$
    BEGIN RAISE EXCEPTION 'Administrative history is immutable'; END $$;
    CREATE TRIGGER immutable_admin_audit BEFORE UPDATE OR DELETE ON banking.admin_audit
        FOR EACH ROW EXECUTE FUNCTION banking.reject_admin_history_rewrite();
    CREATE TRIGGER immutable_manual_reviews BEFORE UPDATE OR DELETE ON kyc.manual_reviews
        FOR EACH ROW EXECUTE FUNCTION banking.reject_admin_history_rewrite();
    CREATE TRIGGER immutable_support_messages BEFORE UPDATE OR DELETE ON banking.support_messages
        FOR EACH ROW EXECUTE FUNCTION banking.reject_admin_history_rewrite();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121223035_DesktopWorkflows') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121223035_DesktopWorkflows', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    ALTER TABLE banking.transactions ADD "Memo" character varying(280);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    ALTER TABLE banking.profile_settings ADD "AvatarJpeg" bytea;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    ALTER TABLE banking.admin_audit ADD "RelatedTransactionId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    CREATE UNIQUE INDEX "IX_admin_audit_RelatedTransactionId" ON banking.admin_audit ("RelatedTransactionId") WHERE "Action" = 'TransactionCompensation';
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    ALTER TABLE banking.admin_audit ADD CONSTRAINT "FK_admin_audit_transactions_RelatedTransactionId" FOREIGN KEY ("RelatedTransactionId") REFERENCES banking.transactions ("Id") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224713_DesktopStatementsAndProfile') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121224713_DesktopStatementsAndProfile', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.notification_receipts DROP CONSTRAINT "FK_notification_receipts_notifications_NotificationId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    DROP INDEX banking."IX_notification_receipts_NotificationId";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.notifications ADD CONSTRAINT "AK_notifications_Id_OwnerId" UNIQUE ("Id", "OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.support_requests ADD CONSTRAINT ck_support_state CHECK ("Status" IN ('Open','Closed') AND "Kind" IN ('Message','Callback'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.profile_settings ADD CONSTRAINT ck_settings_avatar CHECK ("AvatarJpeg" IS NULL OR octet_length("AvatarJpeg") <= 262144);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.profile_settings ADD CONSTRAINT ck_settings_currency CHECK ("DefaultCurrency" IN ('UAH','USD','EUR'));
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    CREATE INDEX "IX_notification_receipts_NotificationId_OwnerId" ON banking.notification_receipts ("NotificationId", "OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.cards ADD CONSTRAINT ck_card_limits CHECK ("MonthlyLimitMinorUnits" > 0 AND "MonthlyLimitMinorUnits" <= 1000000000000 AND "SpentMinorUnits" >= 0);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    ALTER TABLE banking.notification_receipts ADD CONSTRAINT "FK_notification_receipts_notifications_NotificationId_OwnerId" FOREIGN KEY ("NotificationId", "OwnerId") REFERENCES banking.notifications ("Id", "OwnerId") ON DELETE RESTRICT;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121224949_DesktopDataConstraints') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121224949_DesktopDataConstraints', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121225817_EncryptedIdentitySnapshots') THEN
    CREATE TABLE kyc.identity_snapshots (
        "Id" uuid NOT NULL,
        "VerificationId" uuid NOT NULL,
        "Ciphertext" character varying(8192) NOT NULL,
        "Digest" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_identity_snapshots" PRIMARY KEY ("Id"),
        CONSTRAINT "FK_identity_snapshots_verifications_VerificationId" FOREIGN KEY ("VerificationId") REFERENCES kyc.verifications ("Id") ON DELETE RESTRICT
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121225817_EncryptedIdentitySnapshots') THEN
    CREATE INDEX "IX_identity_snapshots_VerificationId_CreatedAt_Id" ON kyc.identity_snapshots ("VerificationId", "CreatedAt", "Id");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121225817_EncryptedIdentitySnapshots') THEN
    ALTER TABLE kyc.identity_snapshots ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON kyc.identity_snapshots FROM PUBLIC;
    DO $$ DECLARE client_role text; BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
            IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname=client_role) THEN
                EXECUTE format('REVOKE ALL ON kyc.identity_snapshots FROM %I',client_role);
            END IF;
        END LOOP;
    END $$;
    CREATE TRIGGER immutable_identity_snapshots BEFORE UPDATE OR DELETE ON kyc.identity_snapshots
        FOR EACH ROW EXECUTE FUNCTION banking.reject_admin_history_rewrite();
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121225817_EncryptedIdentitySnapshots') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121225817_EncryptedIdentitySnapshots', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121231733_KycReviewSearch') THEN
    ALTER TABLE kyc.identity_snapshots ADD "TaxFingerprint" character varying(64);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121231733_KycReviewSearch') THEN
    CREATE INDEX "IX_identity_snapshots_TaxFingerprint" ON kyc.identity_snapshots ("TaxFingerprint");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261121231733_KycReviewSearch') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261121231733_KycReviewSearch', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    CREATE TABLE banking.telegram_link_tokens (
        "Id" uuid NOT NULL,
        "UserId" uuid NOT NULL,
        "TokenHash" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "ConsumedAt" timestamp with time zone,
        CONSTRAINT "PK_telegram_link_tokens" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    CREATE TABLE banking.telegram_links (
        "UserId" uuid NOT NULL,
        "TelegramUserId" bigint NOT NULL,
        "ChatId" bigint NOT NULL,
        "Username" character varying(64),
        "LinkedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_telegram_links" PRIMARY KEY ("UserId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    CREATE UNIQUE INDEX "IX_telegram_link_tokens_TokenHash" ON banking.telegram_link_tokens ("TokenHash");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    CREATE INDEX "IX_telegram_link_tokens_UserId_CreatedAt" ON banking.telegram_link_tokens ("UserId", "CreatedAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    CREATE UNIQUE INDEX "IX_telegram_links_TelegramUserId" ON banking.telegram_links ("TelegramUserId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261209205125_AddTelegramLinking') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261209205125_AddTelegramLinking', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261211212208_AddTelegramLinkReservations') THEN
    ALTER TABLE banking.telegram_link_tokens ADD "PendingChatId" bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261211212208_AddTelegramLinkReservations') THEN
    ALTER TABLE banking.telegram_link_tokens ADD "PendingTelegramUserId" bigint;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261211212208_AddTelegramLinkReservations') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261211212208_AddTelegramLinkReservations', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261212230411_IndividualCardFreeze') THEN
    ALTER TABLE banking.cards ADD "IndividuallyFrozen" boolean NOT NULL DEFAULT FALSE;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261212230411_IndividualCardFreeze') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261212230411_IndividualCardFreeze', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213000643_SessionRegistry') THEN
    CREATE TABLE banking.login_sessions (
        "OwnerId" uuid NOT NULL,
        "Id" uuid NOT NULL,
        "Device" character varying(80) NOT NULL,
        "LastActive" timestamp with time zone NOT NULL,
        "Revoked" boolean NOT NULL,
        CONSTRAINT "PK_login_sessions" PRIMARY KEY ("OwnerId", "Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213000643_SessionRegistry') THEN
    ALTER TABLE banking.login_sessions ENABLE ROW LEVEL SECURITY;
    REVOKE ALL ON banking.login_sessions FROM PUBLIC;
    DO $permissions$ DECLARE client_role text; BEGIN
        FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
            IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname = client_role) THEN
                EXECUTE format('REVOKE ALL ON banking.login_sessions FROM %I', client_role);
            END IF;
        END LOOP;
    END $permissions$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213000643_SessionRegistry') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261213000643_SessionRegistry', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213120811_AddTelegramUpdateIdempotency') THEN
    CREATE TABLE banking.telegram_processed_updates (
        "UpdateId" bigint NOT NULL,
        "LeaseExpiresAt" timestamp with time zone NOT NULL,
        "ProcessedAt" timestamp with time zone,
        CONSTRAINT "PK_telegram_processed_updates" PRIMARY KEY ("UpdateId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213120811_AddTelegramUpdateIdempotency') THEN
    CREATE INDEX "IX_telegram_processed_updates_LeaseExpiresAt" ON banking.telegram_processed_updates ("LeaseExpiresAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213120811_AddTelegramUpdateIdempotency') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261213120811_AddTelegramUpdateIdempotency', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213220956_AddTelegramPhoneNumber') THEN
    ALTER TABLE banking.telegram_links ADD "PhoneNumber" character varying(16);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213220956_AddTelegramPhoneNumber') THEN
    CREATE UNIQUE INDEX "IX_telegram_links_PhoneNumber" ON banking.telegram_links ("PhoneNumber") WHERE "PhoneNumber" IS NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261213220956_AddTelegramPhoneNumber') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261213220956_AddTelegramPhoneNumber', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215204456_AddTelegramPasswordRecoveries') THEN
    CREATE TABLE banking.telegram_password_recoveries (
        "UserId" uuid NOT NULL,
        "CodeHash" character varying(64) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "ExpiresAt" timestamp with time zone NOT NULL,
        "FailedAttempts" integer NOT NULL,
        "ConsumedAt" timestamp with time zone,
        "LastRequestedAt" timestamp with time zone NOT NULL,
        "WindowStartedAt" timestamp with time zone NOT NULL,
        "RequestsInWindow" integer NOT NULL,
        CONSTRAINT "PK_telegram_password_recoveries" PRIMARY KEY ("UserId")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215204456_AddTelegramPasswordRecoveries') THEN
    CREATE INDEX "IX_telegram_password_recoveries_ExpiresAt" ON banking.telegram_password_recoveries ("ExpiresAt");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261215204456_AddTelegramPasswordRecoveries') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261215204456_AddTelegramPasswordRecoveries', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221194012_AddKycPersonalDetails') THEN
    CREATE TABLE kyc.personal_details (
        "Id" uuid NOT NULL,
        "OwnerId" uuid NOT NULL,
        "FullName" character varying(100) NOT NULL,
        "TaxNumber" character varying(10) NOT NULL,
        "DocumentType" character varying(16) NOT NULL,
        "DocumentNumber" character varying(32) NOT NULL,
        "DateOfIssue" date NOT NULL,
        "IssuingAuthority" character varying(200) NOT NULL,
        "CreatedAt" timestamp with time zone NOT NULL,
        "UpdatedAt" timestamp with time zone NOT NULL,
        CONSTRAINT "PK_personal_details" PRIMARY KEY ("Id")
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221194012_AddKycPersonalDetails') THEN
    CREATE UNIQUE INDEX "IX_personal_details_OwnerId" ON kyc.personal_details ("OwnerId");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261221194012_AddKycPersonalDetails') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261221194012_AddKycPersonalDetails', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225190034_AddCardPin') THEN
    ALTER TABLE banking.cards ADD "PinHash" character varying(200);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225190034_AddCardPin') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225190034_AddCardPin', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225193228_AddTransactionMetadata') THEN
    ALTER TABLE banking.transactions ADD "CardId" uuid;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225193228_AddTransactionMetadata') THEN
    ALTER TABLE banking.transactions ADD "Category" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225193228_AddTransactionMetadata') THEN
    ALTER TABLE banking.transactions ADD "Merchant" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225193228_AddTransactionMetadata') THEN
    ALTER TABLE banking.transactions ADD "Reference" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225193228_AddTransactionMetadata') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225193228_AddTransactionMetadata', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225200910_FixTransactionMetadata') THEN
    ALTER TABLE banking.transactions ALTER COLUMN "Reference" TYPE character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225200910_FixTransactionMetadata') THEN
    ALTER TABLE banking.transactions ALTER COLUMN "Merchant" TYPE character varying(120);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225200910_FixTransactionMetadata') THEN
    ALTER TABLE banking.transactions ALTER COLUMN "Category" TYPE character varying(32);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225200910_FixTransactionMetadata') THEN
    CREATE INDEX "IX_transactions_Reference" ON banking.transactions ("Reference");
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261225200910_FixTransactionMetadata') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261225200910_FixTransactionMetadata', '10.0.13');
    END IF;
END $EF$;
COMMIT;

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    DO $$ BEGIN
        IF EXISTS(SELECT 1 FROM kyc.personal_details) THEN
            RAISE EXCEPTION 'kyc.personal_details contains unencrypted rows. Export or delete them, then run this migration again.';
        END IF;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "DateOfIssue";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "DocumentNumber";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "DocumentType";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "FullName";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "IssuingAuthority";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details DROP COLUMN "TaxNumber";
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    ALTER TABLE kyc.personal_details ADD "Ciphertext" character varying(8192) NOT NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    DO $$ DECLARE table_name text; client_role text; BEGIN
        FOREACH table_name IN ARRAY ARRAY['kyc.personal_details','banking.telegram_links','banking.telegram_link_tokens',
            'banking.telegram_processed_updates','banking.telegram_password_recoveries'] LOOP
            EXECUTE format('ALTER TABLE %s ENABLE ROW LEVEL SECURITY',table_name);
            EXECUTE format('REVOKE ALL ON %s FROM PUBLIC',table_name);
            FOREACH client_role IN ARRAY ARRAY['anon','authenticated'] LOOP
                IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname=client_role) THEN
                    EXECUTE format('REVOKE ALL ON %s FROM %I',table_name,client_role);
                END IF;
            END LOOP;
        END LOOP;
    END $$;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261226090647_ProtectPersonalData') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261226090647_ProtectPersonalData', '10.0.13');
    END IF;
END $EF$;
COMMIT;

