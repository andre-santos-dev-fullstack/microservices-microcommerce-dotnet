#!/bin/sh
# Executado pelo container do PostgreSQL apenas na primeira inicialização (volume vazio).
# O banco do Catalog é criado pelo próprio container via POSTGRES_DB; aqui criamos o do Order.
# Os serviços compartilham o servidor, mas não os bancos: cada um só conhece a própria connection string.
set -eu

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres <<-EOSQL
    SELECT 'CREATE DATABASE "${ORDER_DB}" OWNER "${POSTGRES_USER}"'
    WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = '${ORDER_DB}')\gexec
EOSQL

echo "Banco ${ORDER_DB} pronto."
