#!/bin/sh
# False users only. Accepts user "test", password "test-pass", code 123456, joined or separate.
u=$(sed -n 1p "$1"); p=$(sed -n 2p "$1"); mode=joined
case "$p" in SCRV1:*) mode=separate; a=$(echo "$p" | cut -d: -f2 | base64 -d); b=$(echo "$p" | cut -d: -f3 | base64 -d); p="$a$b";; esac
if [ "$u" = test ] && [ "$p" = test-pass123456 ]; then echo "CHECK $mode: accepted"; exit 0; fi
echo "CHECK $mode: refused"; exit 1
