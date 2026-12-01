@echo off

echo Start Docker Compose...

cd /d "%~dp0\SocialBackEnd"

docker compose --env-file .env.prod up --build -d

echo Start .NET App...

cd /d "%~dp0\SocialBackend"

dotnet run --reload

pause