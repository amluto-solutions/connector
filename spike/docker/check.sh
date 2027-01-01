#!/bin/sh
# False users only. The user "once" has the password "test-pass" and any code, but each code works one time.
# Accepts user "plain" with "test-pass" and no code, and user "test", password "test-pass", code 123456, joined or separate.
u=$(sed -n 1p "$1"); p=$(sed -n 2p "$1"); mode=joined
case "$p" in SCRV1:*) mode=separate; a=$(echo "$p" | cut -d: -f2 | base64 -d); b=$(echo "$p" | cut -d: -f3 | base64 -d); p="$a$b";; esac
if [ "$u" = test ] && [ "$p" = test-pass123456 ]; then echo "CHECK $mode: accepted"; exit 0; fi
if [ "$u" = once ] && [ "${p%??????}" = test-pass ] && mkdir "/tmp/used-${p#test-pass}" 2>/dev/null; then echo "CHECK $mode: accepted, one time"; exit 0; fi
if [ "$u" = plain ] && [ "$p" = test-pass ]; then echo "CHECK plain: accepted"; exit 0; fi
echo "CHECK $mode: refused"; exit 1
