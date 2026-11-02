FROM mcr.microsoft.com/dotnet/sdk:10.0.403@sha256:de4fe90a98845d75910b9769662465c84de1a934665c431279d1382b2bddc02b AS build
WORKDIR /src
COPY . .
RUN dotnet restore TicketFlow.slnx --locked-mode \
 && dotnet publish src/TicketFlow.Api -c Release --no-restore -o /out/api -p:UseAppHost=false \
 && dotnet publish src/TicketFlow.Worker -c Release --no-restore -o /out/worker -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.14@sha256:de0ee358cdd672f7017a003bed21e9ac9ed48a27c922a59b18175b6e82fa7fee AS api
WORKDIR /app
COPY --from=build /out/api .
COPY --chmod=755 deploy/entrypoint.sh /app/entrypoint.sh
COPY web/public/fonts/*OFL.txt /app/licenses/
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
RUN dotnet TicketFlow.Api.dll --install-pdf-browser \
 && chmod -R a+rX /app/.playwright /ms-playwright
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["/app/entrypoint.sh", "TicketFlow.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0.14@sha256:de0ee358cdd672f7017a003bed21e9ac9ed48a27c922a59b18175b6e82fa7fee AS worker
WORKDIR /app
COPY --from=build /out/worker .
COPY --chmod=755 deploy/entrypoint.sh /app/entrypoint.sh
USER $APP_UID
ENTRYPOINT ["/app/entrypoint.sh", "TicketFlow.Worker.dll"]
