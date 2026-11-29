create table if not exists trading.portfolio_equity_peaks (
    account_scope text not null,
    day_utc date not null,
    starting_equity numeric not null,
    peak_equity numeric not null,
    primary key (account_scope, day_utc)
);
