#!/usr/bin/env bash
set -euo pipefail

# Roslyn compiles the full EF migration history on a fresh runner in both jobs.
swap_file="$(mktemp "${RUNNER_TEMP:?}/oryx-compiler-swap.XXXXXXXX")"
fallocate -l 6G "$swap_file"
sudo mkswap "$swap_file"
sudo swapon "$swap_file"
free -h
