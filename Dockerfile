# Runs the build and the test suite on Linux in a clean container, with nothing from the host
# but the sources.
#
#   docker build -t fmannotations-test .
#   docker run --rm fmannotations-test
#
# Alpine (musl) instead of Debian (glibc):
#
#   docker build --build-arg SDK_TAG=10.0-alpine -t fmannotations-test:alpine .
#
# The only prerequisite is the .NET 10 SDK, which brings the net10.0 runtime the tests run on.
# The net8.0/net9.0 reference packs for the library's other targets are restored from nuget.org,
# so no extra runtimes are installed.
ARG SDK_TAG=10.0
FROM mcr.microsoft.com/dotnet/sdk:${SDK_TAG}

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

# Run as the image's unprivileged user, as a CI runner or a developer machine would: a test that
# writes outside its temp directory or the repository then fails here instead of passing as root.
USER app
WORKDIR /home/app/src

# Restore first, from the project files alone, so the package layer is reused until a project
# file changes. The library's csproj reads VERSION during evaluation, so it comes along too.
COPY --chown=app:app fmverify.slnx VERSION ./
COPY --chown=app:app src/Fmverify.Annotations/Fmverify.Annotations.csproj src/Fmverify.Annotations/
COPY --chown=app:app src/Fmverify.Annotations.Analyzers/Fmverify.Annotations.Analyzers.csproj src/Fmverify.Annotations.Analyzers/
COPY --chown=app:app test/Fmannotations.Tests/Fmannotations.Tests.csproj test/Fmannotations.Tests/
RUN dotnet restore fmverify.slnx

COPY --chown=app:app . .
RUN dotnet build fmverify.slnx -c Release --no-restore -warnaserror

# The tests run when the container starts, not while the image builds, so a failing test is a
# failed `docker run` with its output, and the image can be rerun without rebuilding.
CMD ["dotnet", "test", "fmverify.slnx", "-c", "Release", "--no-build", "--logger", "console;verbosity=normal"]
