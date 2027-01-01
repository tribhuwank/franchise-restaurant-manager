FROM postgres:16-alpine
RUN apk add --no-cache tzdata gnupg
COPY backup.sh /backup.sh
ENTRYPOINT ["/bin/sh", "-c", "echo '30 2 * * * /bin/sh /backup.sh >> /backups/backup.log 2>&1' > /etc/crontabs/root && exec crond -f -l 8"]
