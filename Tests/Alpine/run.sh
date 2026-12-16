#!/bin/sh
set -eu

repo_root=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)

for alpine_version in 3.20 3.23; do
    image="fusedotnet-alpine-${alpine_version}"
    docker build --pull \
        --build-arg "ALPINE_VERSION=${alpine_version}" \
        --tag "${image}" \
        --file "${repo_root}/Tests/Alpine/Dockerfile" \
        "${repo_root}"
    docker run --rm "${image}"
done
