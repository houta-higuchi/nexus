\getenv password SIGNOZ_DB_PASSWORD
CREATE ROLE signoz LOGIN PASSWORD :'password';
CREATE DATABASE signoz OWNER signoz;
