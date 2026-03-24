# ============================================================
# Stage 1: builder
# Clona i sorgenti di etcd e compila i binari con Go
# ============================================================
FROM golang:1.23-alpine AS builder

# Dipendenze di build
RUN apk add --no-cache \
    bash \
    git \
    make \
    gcc \
    musl-dev

# Versione di etcd da buildare (sovrascrivibile con --build-arg)
ARG ETCD_VERSION=v3.5.18

WORKDIR /build

# Clona solo il tag richiesto (shallow clone per velocità)
RUN git clone \
    --branch "${ETCD_VERSION}" \
    --depth  1 \
    https://github.com/etcd-io/etcd.git .

# Compila etcd, etcdctl ed etcdutl
RUN ./build.sh

# ============================================================
# Stage 2: final
# Immagine minimale con i soli binari necessari
# ============================================================
FROM alpine:3.21 AS final

# Certificati CA necessari per TLS
RUN apk add --no-cache ca-certificates tzdata

# Copia i binari dal builder
COPY --from=builder /build/bin/etcd    /usr/local/bin/etcd
COPY --from=builder /build/bin/etcdctl /usr/local/bin/etcdctl
COPY --from=builder /build/bin/etcdutl /usr/local/bin/etcdutl

# Directory dati di default
RUN mkdir -p /var/lib/etcd && \
    chmod 700 /var/lib/etcd

# Porta client (2379) e porta peer (2380)
EXPOSE 2379 2380

VOLUME ["/var/lib/etcd"]

# Healthcheck basato su etcdctl endpoint health
HEALTHCHECK --interval=15s --timeout=5s --start-period=15s --retries=3 \
    CMD etcdctl endpoint health || exit 1

ENTRYPOINT ["/usr/local/bin/etcd"]
#CMD [ \
#    "--data-dir=/var/lib/etcd", \
#    "--listen-client-urls=http://0.0.0.0:2379", \
#    "--advertise-client-urls=http://0.0.0.0:2379", \
#    "--listen-peer-urls=http://0.0.0.0:2380", \
#    "--initial-advertise-peer-urls=http://0.0.0.0:2380" \
#]
