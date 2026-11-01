#!/bin/sh
set -eu
export ConnectionStrings__Sql="$(cat /run/secrets/sql-connection)"
export ConnectionStrings__Redis="$(cat /run/secrets/redis-connection)"
export ConnectionStrings__Rabbit="$(cat /run/secrets/rabbit-connection)"
export Jwt__SigningKey="$(cat /run/secrets/jwt-key)"
exec dotnet "$@"
