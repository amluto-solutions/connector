#!/bin/sh
# Makes new keys at each start and writes client profiles to /out.
set -e
cd /tmp
openssl req -x509 -newkey rsa:2048 -nodes -days 30 -keyout ca.key -out ca.crt -subj /CN=test-ca 2>/dev/null
openssl req -newkey rsa:2048 -nodes -keyout s.key -out s.csr -subj /CN=test-server 2>/dev/null
printf 'extendedKeyUsage=serverAuth\nkeyUsage=digitalSignature,keyEncipherment\n' > ext
openssl x509 -req -in s.csr -CA ca.crt -CAkey ca.key -CAcreateserial -days 30 -out s.crt -extfile ext 2>/dev/null
mkdir -p /dev/net; [ -c /dev/net/tun ] || mknod /dev/net/tun c 10 200
for m in scrv1 concat; do cat > /out/test-$m.ovpn <<P
client
dev tun
proto tcp-client
remote 127.0.0.1 11940
nobind
auth-user-pass
static-challenge "6-digit code" 1 $m
remote-cert-tls server
<ca>
$(cat ca.crt)
</ca>
P
done
# A DNS server that only the VPN reaches. "inside.test" exists nowhere else; other names go to the normal DNS.
(while ! ip addr show tun0 2>/dev/null | grep -q 10.99.99.1; do sleep .2; done
 dnsmasq --keep-in-foreground --interface=tun0 --bind-interfaces --address=/inside.test/10.99.99.77 --log-queries --log-facility=-) &
exec openvpn --dev tun --proto tcp-server --port 1194 --server 10.99.99.0 255.255.255.0 --topology subnet \
  --ca ca.crt --cert s.crt --key s.key --dh none --verify-client-cert none --username-as-common-name \
  --script-security 2 --auth-user-pass-verify /srv/check.sh via-file --push "dhcp-option DNS 10.99.99.1" --keepalive 5 20 --verb 1
