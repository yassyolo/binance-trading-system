comment on table trading.portfolio_equity_peaks is
    'First observed and highest Binance portfolio equity per account scope and UTC date. Used for daily drawdown across service restarts.';
comment on column trading.portfolio_equity_peaks.account_scope is
    'Configured Binance endpoint, trading environment, logical account ID and reporting currency.';
comment on column trading.portfolio_equity_peaks.starting_equity is
    'First observed equity for the UTC date. The sample may occur after midnight.';
comment on column trading.portfolio_equity_peaks.peak_equity is
    'Highest observed equity for the same scope and UTC date.';

comment on table trading.risk_admission_reservations is
    'Temporary budget reserved for approved entry signals while exchange execution is in flight or unconfirmed.';
comment on column trading.risk_admission_reservations.account_scope is
    'Configured Binance endpoint, trading environment and logical account ID.';
comment on column trading.risk_admission_reservations.signal_id is
    'Trading signal ID used to complete or release the reservation.';
comment on column trading.risk_admission_reservations.expires_at_utc is
    'Expiry of the admission budget hold. Expiry does not confirm exchange order status.';
comment on column trading.risk_admission_reservations.notional is
    'Estimated gross value of the proposed position at admission.';
comment on column trading.risk_admission_reservations.required_margin is
    'Estimated initial margin plus the configured cost buffer.';
comment on column trading.risk_admission_reservations.stop_risk is
    'Estimated loss to the proposed stop plus the configured cost buffer.';
