create table if not exists trading.risk_admission_reservations (
    account_scope text not null,
    signal_id text not null,
    bot_name text not null,
    symbol text not null,
    side integer not null,
    quantity numeric not null check (quantity > 0),
    notional numeric not null check (notional > 0),
    expires_at_utc timestamptz not null,
    required_margin numeric not null check (required_margin > 0),
    stop_risk numeric not null check (stop_risk > 0),
    primary key (account_scope, signal_id)
);

create index if not exists risk_admission_reservations_expiry
    on trading.risk_admission_reservations (account_scope, expires_at_utc);
