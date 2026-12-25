# The nightly backup's tools, put in when the image is built, so a restart without internet can't switch the backups off.
FROM postgres:16-alpine
RUN apk add --no-cache tzdata rclone gnupg
