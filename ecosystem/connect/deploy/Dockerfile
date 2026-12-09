FROM node:22-bookworm-slim
WORKDIR /app
COPY --chown=node:node server.js handoff.js listening.js backup.cjs ./
COPY --chown=node:node web ./web
RUN mkdir /data && chown node:node /data
USER node
ENV AURALITH_BIND=0.0.0.0 AURALITH_TLS_PROXY=1 AURALITH_DATA_FILE=/data/relay.json PORT=8787
EXPOSE 8787
HEALTHCHECK --interval=30s --timeout=5s CMD node -e "fetch('http://127.0.0.1:8787/healthz').then(r=>process.exit(r.ok?0:1)).catch(()=>process.exit(1))"
CMD ["node","server.js"]
