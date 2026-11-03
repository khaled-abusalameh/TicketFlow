#!/usr/bin/env bash
set -euo pipefail
mkdir -p artifacts/security/images "$RUNNER_TEMP/trivy"
release=https://github.com/aquasecurity/trivy/releases/download/v0.76.1
curl --fail -L "$release/trivy_0.76.1_Linux-64bit.tar.gz" -o "$RUNNER_TEMP/trivy/trivy_0.76.1_Linux-64bit.tar.gz"
curl --fail -L "$release/trivy_0.76.1_checksums.txt" -o "$RUNNER_TEMP/trivy/checksums.txt"
(cd "$RUNNER_TEMP/trivy" && grep ' trivy_0.76.1_Linux-64bit.tar.gz$' checksums.txt | sha256sum -c -)
tar -xzf "$RUNNER_TEMP/trivy/trivy_0.76.1_Linux-64bit.tar.gz" -C "$RUNNER_TEMP/trivy"
scanner="$RUNNER_TEMP/trivy/trivy"
"$scanner" --version > artifacts/security/scanner.txt
docker compose --env-file "$COMPOSE_ENV" config --images | sort -u > artifacts/security/images.txt
index=0
while IFS= read -r image; do
  index=$((index+1))
  printf '%s\t%s\n' "$index" "$image" >> artifacts/security/image-index.tsv
  # Keep unfixed and all-severity findings. A completed scan is not a release approval.
  "$scanner" image --timeout 15m --scanners vuln,license --list-all-pkgs --format json --output "artifacts/security/images/$index.json" "$image"
done < artifacts/security/images.txt
"$scanner" --version > artifacts/security/scanner.txt
