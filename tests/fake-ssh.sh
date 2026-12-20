#!/bin/sh
# Falešné ssh pro ProdErrorsCheck --ssh: zahodí volby a cíl a příkaz „ze serveru“ pustí tady (stdin = skript hlídače).
while [ $# -gt 0 ]; do case $1 in -o) shift 2;; -*) shift;; *) break;; esac; done
shift
exec sh -c "$1"
