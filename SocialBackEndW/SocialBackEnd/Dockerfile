# Ubuntu 24.04 (noble) variants of the official .NET 8 images.
FROM mcr.microsoft.com/dotnet/sdk:8.0-noble AS build
WORKDIR /src
# Restored in its own layer, so changing code does not download every package again.
COPY SocialBackEnd.csproj ./
RUN dotnet restore SocialBackEnd.csproj
COPY . .
RUN dotnet publish SocialBackEnd.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0-noble
WORKDIR /app
COPY --from=build /app .
# The app refuses to start without wwwroot, and Git ignores that folder.
RUN mkdir -p wwwroot && chown app wwwroot
USER app
ENV ASPNETCORE_URLS=http://+:5019
EXPOSE 5019
ENTRYPOINT ["dotnet", "SocialBackEnd.dll"]
