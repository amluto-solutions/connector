#!/bin/sh
# Makes new keys at each start and writes client profiles to /out.
set -e
cd /tmp
openssl req -x509 -newkey rsa:2048 -nodes -days 30 -keyout ca.key -out ca.crt -subj /CN=test-ca 2>/dev/null
openssl req -newkey rsa:2048 -nodes -keyout s.key -out s.csr -subj /CN=test-server 2>/dev/null
printf 'extendedKeyUsage=serverAuth\nkeyUsage=digitalSignature,keyEncipherment\n' > ext
openssl x509 -req -in s.csr -CA ca.crt -CAkey ca.key -CAcreateserial -days 30 -out s.crt -extfile ext 2>/dev/null
openssl req -newkey rsa:2048 -nodes -keyout c.key -out c.csr -subj /CN=test-client 2>/dev/null
printf 'extendedKeyUsage=clientAuth\nkeyUsage=digitalSignature\n' > cext
openssl x509 -req -in c.csr -CA ca.crt -CAkey ca.key -CAcreateserial -days 30 -out c.crt -extfile cext 2>/dev/null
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
# User name and password without a code: the user "plain" on the first server.
sed '/static-challenge/d' /out/test-concat.ovpn > /out/test-plain.ovpn
# Only a certificate: a second server, without a user name.
{ sed '/static-challenge/d;/auth-user-pass/d;s/11940/11941/' /out/test-concat.ovpn; echo '<cert>'; cat c.crt; echo '</cert>'; echo '<key>'; cat c.key; echo '</key>'; } > /out/test-cert.ovpn
openvpn --dev tun1 --proto tcp-server --port 1195 --server 10.99.98.0 255.255.255.0 --topology subnet \
  --ca ca.crt --cert s.crt --key s.key --dh none --remote-cert-tls client --keepalive 5 20 --verb 1 &
# A DNS server that only the VPN reaches. "inside.test" exists nowhere else; other names go to the normal DNS.
(while ! ip addr show tun0 2>/dev/null | grep -q 10.99.99.1; do sleep .2; done
 dnsmasq --keep-in-foreground --interface=tun0 --bind-interfaces --address=/inside.test/10.99.99.77 --log-queries --log-facility=-) &
# A real server can give other options at each connection. Windows then must make the tunnel again.
printf '#!/bin/sh\necho "push \\"route 10.77.$(( $(date +%%s) %% 250 )).0 255.255.255.0\\"" > "$1"\n' > /srv/options.sh; chmod +x /srv/options.sh
exec openvpn --dev tun0 --proto tcp-server --port 1194 --server 10.99.99.0 255.255.255.0 --topology subnet \
  --ca ca.crt --cert s.crt --key s.key --dh none --verify-client-cert none --username-as-common-name \
  --script-security 2 --client-connect /srv/options.sh --auth-user-pass-verify /srv/check.sh via-file --push "dhcp-option DNS 10.99.99.1" --keepalive 5 20 --verb 1
