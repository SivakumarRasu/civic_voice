FROM mcr.microsoft.com/devcontainers/dotnet:2-10.0

COPY mssql/installSQLtools.sh installSQLtools.sh
RUN bash ./installSQLtools.sh \
     && apt-get clean -y && rm -rf /var/lib/apt/lists/* /tmp/library-scripts
ENV PATH="${PATH}:/opt/mssql-tools18/bin:/home/vscode/.dotnet/tools"
