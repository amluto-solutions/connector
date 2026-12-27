FROM alpine:3
RUN apk add --no-cache openvpn openssl dnsmasq
COPY start.sh check.sh /srv/
RUN chmod +x /srv/*.sh
CMD ["/srv/start.sh"]
