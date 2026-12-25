FROM python:3.12-alpine@sha256:3ed2b2d6f92e4b4fce1ae0ea0e6759f05799626387ec288962e947565ab7d3dc
COPY rows.csv workload.py /
USER 65534:65534
ENTRYPOINT ["/usr/bin/env", "-i", "/usr/local/bin/python3", "-I", "-S", "-B", "/workload.py"]
