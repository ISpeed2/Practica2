begin;
create table if not exists suppliers (
    id int generated always as identity primary key,
    inn text not null unique, name text not null unique,
    city text, phone text, rating numeric not null check (rating between 1 and 5)
);
create table if not exists products (
    id int generated always as identity primary key,
    sku text not null unique check (sku ~ '^ART-[0-9]{4}$'),
    name text not null, category text not null, unit text not null,
    stock int not null check (stock >= 0),
    price numeric(14,2) not null check (price > 0),
    supplier_id int not null references suppliers,
    last_delivery date not null
);
create table if not exists reservations (
    id bigint generated always as identity primary key,
    product_id int not null references products,
    client_ip inet not null, quantity int not null check (quantity > 0),
    created_at timestamptz not null default now()
);
create table if not exists ip_access (
    ip inet primary key check (family(ip)=4 and masklen(ip)=32),
    role text not null check (role in ('admin','client','denied')),
    device text, comment text, expires_at timestamptz
);
create table if not exists audit_log (
    id bigint generated always as identity primary key,
    ip inet not null, action text not null, result text not null,
    created_at timestamptz not null default now()
);
create table if not exists imports (
    id bigint generated always as identity primary key,
    created_at timestamptz not null default now(),
    accepted int not null check (accepted >= 0),
    rejected int not null check (rejected >= 0)
);
create table if not exists import_errors (
    id bigint generated always as identity primary key,
    import_id bigint not null references imports,
    sheet text not null, row_number int not null, reason text not null
);
alter table imports add column if not exists supplier_count int not null default 0;

-- A reservation and the stock decrease succeed or roll back together.
create or replace function reserve_stock() returns trigger language plpgsql as $$
begin
    update products set stock = stock - new.quantity
    where id = new.product_id and new.quantity > 0 and stock >= new.quantity;
    if not found then
        raise exception 'Insufficient stock or invalid product' using errcode = 'P1001';
    end if;
    return new;
end;
$$;
create or replace trigger reserve_before_insert before insert on reservations
for each row execute function reserve_stock();
commit;

create index if not exists audit_log_created_idx on audit_log (created_at desc);
create index if not exists audit_log_ip_created_idx on audit_log (ip, created_at desc);
