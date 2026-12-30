FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY YouTubeClipDownloaderAPI.csproj .
RUN dotnet restore YouTubeClipDownloaderAPI.csproj
COPY . .
RUN dotnet publish YouTubeClipDownloaderAPI.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
RUN apt-get update \
    && apt-get install -y --no-install-recommends ffmpeg fonts-noto-core \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app .

# Reads the visitor's address from the hosting service's proxy, so run this image behind one
ENV ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "YouTubeClipDownloaderAPI.dll"]
