FROM node:22-bookworm-slim AS node

FROM ubuntu:24.04
# Node has no official Ubuntu image; its self-contained files run unchanged on Ubuntu's newer glibc.
COPY --from=node /usr/local/ /usr/local/
WORKDIR /app
# Installs the Linux builds of native packages; node_modules from Windows cannot be reused.
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
# Next.js writes NEXT_PUBLIC_* into the bundle, so changing the API address needs a rebuild.
ARG NEXT_PUBLIC_API_BASE_URL=http://localhost:5019
ENV NEXT_PUBLIC_API_BASE_URL=$NEXT_PUBLIC_API_BASE_URL
RUN npm run build && useradd --system app && chown -R app .next
USER app
EXPOSE 3000
CMD ["npm", "start"]
