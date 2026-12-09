# Sirve el prototipo en http://127.0.0.1:8790/ (solo local, sin dependencias salvo Python). Ctrl+C para parar.
python -m http.server 8790 --bind 127.0.0.1 --directory $PSScriptRoot
