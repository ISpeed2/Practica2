# Проверки склада

Из корня проекта: `dotnet test Sklad.slnx -c Release`.

Для интеграционного теста задай переменную окружения `SKLAD_TEST_DB` со строкой подключения Npgsql к тестовой PostgreSQL. Пример для локального сервиса CI:

```yaml
env:
  SKLAD_TEST_DB: "Host=localhost;Port=5432;Database=sklad_test;Username=postgres;Password=${{ secrets.TEST_DB_PASSWORD }}"
```

Сервис PostgreSQL должен создать эту базу с тем же паролем. Пользователю нужно право CREATE в тестовой базе. Тест создаёт уникальную схему и удаляет её после проверки. Без переменной тест бронирования отмечается как пропущенный. В CI проверь, что пропусков нет.
