# Ohrenzeuge – Image (SPEC 10). Bauen aus dem Repository-Wurzelverzeichnis:
#   docker build -f docker/Dockerfile -t ohrenzeuge .
# Normalerweise baut es die GitLab-Pipeline (.gitlab-ci.yml) und legt es in der Registry ab.
# Der Container spricht nur HTTP auf Port 8080; HTTPS macht der Reverse Proxy davor.

# Muss zum TargetFramework in Directory.Build.props passen (net9.0 → 9.0, net10.0 → 10.0).
ARG DOTNET_VERSION=9.0

# ---- Bauen ---------------------------------------------------------------------------------------
# Läuft auf der Architektur des Bau-Rechners und erzeugt die Ausgabe für die Zielarchitektur (amd64/arm64).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
# Docker/BuildKit setzt TARGETARCH selbst; Kaniko (GitLab-Pipeline) nicht → Standard amd64.
ARG TARGETARCH=amd64
WORKDIR /src

# Erst nur Projektdateien: Der Restore bleibt im Layer-Cache, solange sich keine Abhängigkeit ändert.
# nuget.config kennt nur nuget.org (SPEC 14).
COPY nuget.config Directory.Build.props ./
COPY src/Ohrenzeuge.Web/Ohrenzeuge.Web.csproj src/Ohrenzeuge.Web/
RUN dotnet restore src/Ohrenzeuge.Web/Ohrenzeuge.Web.csproj -a $TARGETARCH

COPY src/Ohrenzeuge.Web/ src/Ohrenzeuge.Web/
# Framework-abhängig für Linux: Nur die nativen Bibliotheken der Zielplattform kommen mit
# (QuestPDF: libQuestPdfSkia.so und libqpdf.so, brauchen nur libstdc++ und zlib aus dem Basis-Image).
RUN dotnet publish src/Ohrenzeuge.Web/Ohrenzeuge.Web.csproj -c Release -a $TARGETARCH --no-restore \
    --self-contained false -p:UseAppHost=false -o /app

# ---- Ausführen -----------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION}
WORKDIR /app

# /data gehört dem Benutzer app: Ein neues benanntes Volume übernimmt beim ersten Start diesen Besitzer.
RUN mkdir -p /data && chown "$APP_UID" /data

COPY --from=build /app ./
# Standard-Editionen fest im Image (SPEC 4.5). Eigene Editionen des Servers liegen in /data/editions-custom
# (Unterordner des Volumes oder schreibgeschützt dorthin eingebunden); gleicher slug ersetzt eine Standard-Edition.
COPY data/editions ./data/editions

# ASPNETCORE_HTTP_PORTS=8080 setzt schon das Basis-Image. Pfade aus SPEC 6; der Rest kommt per Umgebung.
ENV ASPNETCORE_ENVIRONMENT=Production \
    App__EditionsPath=/app/data/editions     App__CustomEditionsPath=/data/editions-custom \
    App__DataPath=/data \
    App__AudioPath=/data/audio \
    MusicKit__PrivateKeyPath=/run/secrets/musickit.p8

# Standardbenutzer der .NET-Images (UID 1654), kein root.
USER $APP_UID
EXPOSE 8080
VOLUME /data

# Das Image hat weder curl noch wget; die App fragt ihr eigenes /healthz ab (Hosting/HealthCheckCommand.cs).
# In der Startphase alle 2 s (Docker ≥ 25), damit der Container schnell „healthy“ meldet; danach alle 30 s.
HEALTHCHECK --interval=30s --timeout=5s --start-period=30s --start-interval=2s --retries=3 \
    CMD ["dotnet", "Ohrenzeuge.Web.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "Ohrenzeuge.Web.dll"]
