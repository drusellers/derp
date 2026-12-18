FROM postgres:18-bookworm AS vector-build
ARG PGVECTOR_VERSION=0.8.2
RUN apt-get update \
    && apt-get install -y --no-install-recommends build-essential ca-certificates curl postgresql-server-dev-18 \
    && curl -fsSL "https://github.com/pgvector/pgvector/archive/refs/tags/v${PGVECTOR_VERSION}.tar.gz" | tar -xz -C /tmp \
    && make -C "/tmp/pgvector-${PGVECTOR_VERSION}" OPTFLAGS="" \
    && make -C "/tmp/pgvector-${PGVECTOR_VERSION}" install DESTDIR=/vector

FROM postgres:18-bookworm
ARG PG_SEARCH_VERSION=0.26.2
COPY --from=vector-build /vector/ /
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl \
    && arch="$(dpkg --print-architecture)" \
    && curl -fsSL "https://github.com/paradedb/paradedb/releases/download/v${PG_SEARCH_VERSION}/postgresql-18-pg-search_${PG_SEARCH_VERSION}-1PARADEDB-bookworm_${arch}.deb" -o /tmp/pg_search.deb \
    && apt-get install -y --no-install-recommends /tmp/pg_search.deb \
    && rm -rf /var/lib/apt/lists/* /tmp/pg_search.deb
# Stock PostgreSQL has no preloaded libraries. Additional custom preload settings
# must retain pg_search in their comma-separated list.
RUN printf "\nshared_preload_libraries = 'pg_search,pg_stat_statements'\n" >> /usr/share/postgresql/postgresql.conf.sample
