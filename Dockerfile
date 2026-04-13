FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY pbsync-smtp-proxy.csproj ./
RUN dotnet restore pbsync-smtp-proxy.csproj

COPY . ./
RUN dotnet publish pbsync-smtp-proxy.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV PBRELAY_PORT=2525 \
    PBRELAY_SMTP_SERVER=smtp.example.com \
    PBRELAY_SMTP_PORT=465 \
    PBRELAY_SMTP_USER=user \
    PBRELAY_SMTP_PASSWORD=password \
    PBRELAY_SMTP_USE_SSL=true

EXPOSE 2525

ENTRYPOINT ["dotnet", "pbsync-smtp-proxy.dll"]
