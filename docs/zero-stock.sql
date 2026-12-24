BEGIN;
SET LOCAL lock_timeout = '3s';
DO $demo$
DECLARE
    item integer;
    before_count bigint;
    after_count bigint;
    remaining integer;
BEGIN
    UPDATE products SET stock = 0 WHERE sku = 'ART-1001' RETURNING id INTO STRICT item;
    SELECT count(*) INTO before_count FROM reservations WHERE product_id = item;
    BEGIN
        INSERT INTO reservations(product_id, client_ip, quantity)
        VALUES (item, '192.0.2.1', 1);
        RAISE EXCEPTION 'Unexpected success: zero-stock reservation accepted';
    EXCEPTION WHEN SQLSTATE 'P1001' THEN
        RAISE NOTICE 'Expected rejection: % (%)', SQLSTATE, SQLERRM;
    END;
    SELECT stock INTO remaining FROM products WHERE id = item;
    SELECT count(*) INTO after_count FROM reservations WHERE product_id = item;
    IF remaining <> 0 OR after_count <> before_count THEN
        RAISE EXCEPTION 'Stock or reservation count changed';
    END IF;
    RAISE NOTICE 'stock = %, new_reservations = %', remaining, after_count - before_count;
END;
$demo$;
ROLLBACK;
