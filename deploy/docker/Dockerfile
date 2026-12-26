# The Docker image (OPS-01), built by deploy/image.mjs from the programs that deploy/package.mjs left in artifacts/program.
# Nothing is run while building, so the image for ARM64 can be built on x64.

FROM scratch AS program-amd64
COPY linux-x64 /app

FROM scratch AS program-arm64
COPY linux-arm64 /app

ARG TARGETARCH
FROM program-${TARGETARCH} AS program

FROM scratch AS data
WORKDIR /data

# Contains only what .NET needs, no shell and no package manager. Its account 1654 has no special rights.
FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled-extra
COPY --from=program --chmod=755 /app /app
COPY --from=data --chown=1654:1654 /data /data
WORKDIR /app
ENV PATH=/app:$PATH \
    ASPNETCORE_HTTP_PORTS=5080 \
    AgFieldHub__DataFolder=/data \
    AgFieldHub__Installation=Docker
VOLUME /data
EXPOSE 5080
# The first start after an update may change a lot of data.
HEALTHCHECK --interval=5m --timeout=30s --start-period=30m --start-interval=5s CMD ["AgFieldHub.Host", "status"]
ENTRYPOINT ["AgFieldHub.Host"]
