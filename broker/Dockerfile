FROM eclipse-mosquitto:2.1.4-alpine@sha256:fa12172a051310efe5bcb7a6a11b77bd5faacb82cbacd7742aa758bf024fd8e4

COPY mosquitto/config/ mosquitto/config/
COPY entrypoint.sh entrypoint.sh

# Credentials are assembled here on startup, so this must be writable.
RUN mkdir -p mosquitto/config/runtime
RUN chown -R mosquitto:mosquitto mosquitto/config/runtime
RUN chmod 0700 mosquitto/config/runtime
RUN chown -R mosquitto:mosquitto mosquitto/config/passwd_file
RUN chmod 0600 mosquitto/config/passwd_file
RUN chown -R mosquitto:mosquitto mosquitto/config/access_control
RUN chmod 0700 mosquitto/config/access_control
EXPOSE 1883

# The mosquitto user, which is uid 1883 in this image. The deployments set the
# same numeric id, since Kubernetes cannot resolve a name.
USER mosquitto

CMD ./entrypoint.sh
