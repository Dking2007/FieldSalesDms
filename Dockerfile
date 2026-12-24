# Ảnh chạy bản demo (Render) hoặc thử trên máy: docker build -t fieldsales . && docker run -p 8080:8080 -e ConnectionStrings__Default=... fieldsales
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/FieldSalesDms.Web/FieldSalesDms.Web.csproj src/FieldSalesDms.Web/
RUN dotnet restore src/FieldSalesDms.Web/FieldSalesDms.Web.csproj
COPY src/ src/
COPY data/ data/
COPY deploy/sql/ deploy/sql/
RUN dotnet publish src/FieldSalesDms.Web -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Máy miễn phí chỉ có 512 MB: GC kiểu máy trạm, ít bộ nhớ hơn
ENV DOTNET_gcServer=0 \
    DOTNET_GCHeapHardLimitPercent=0x4B \
    ASPNETCORE_ENVIRONMENT=Staging
EXPOSE 8080
# Render đặt biến PORT; chạy trên máy thì mặc định 8080. Thêm tham số sau tên ảnh để chạy lệnh, ví dụ: seed-demo --reset
ENTRYPOINT ["sh", "-c", "ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080} exec dotnet FieldSalesDms.Web.dll \"$@\"", "--"]
