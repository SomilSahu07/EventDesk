"""Return EventDesk to its original database and F1 plan. Run only from protected main."""
import argparse
import datetime as dt
import ipaddress
import json
import os
import pathlib
import subprocess
import tempfile
import time
import urllib.request

GROUP = "eventdesk"
APP = "eventdesk-somil07"
PLAN = "eventdesk-free"
FREE_SERVER = "eventdesk-somil07-db"
TEMP_SERVER = "eventdesk-somil07-eval26"
TEMP_DB = "DeskEvaluation"
RULE = "eventdesk-eval-return"
ORIGINAL = "DeskEvaluation__Original"
BASELINE = "DeskEvaluation__Baseline"
TEMPORARY = "DeskEvaluation__Temporary"
LIVE = "ConnectionStrings__Desk"
END = dt.datetime(2027, 1, 2, 12, 37, tzinfo=dt.timezone.utc)
TOOL = str(pathlib.Path(__file__).parent / "EvaluationDatabase/bin/Release/net10.0/EvaluationDatabase.dll")

def az(*args, raw=False):
    proc = subprocess.run(["az", *args, "--only-show-errors", "-o", "json"],
                          capture_output=True, text=True)
    if proc.returncode:
        # CLI arguments and diagnostic bodies may contain configuration values.
        raise RuntimeError("Azure request failed: " + " ".join(args[:2]))
    return proc.stdout if raw else json.loads(proc.stdout or "null")

def settings():
    return {r["name"]: r["value"] for r in az("webapp","config","appsettings","list","-g",GROUP,"-n",APP)}

def set_settings(changes):
    with tempfile.NamedTemporaryFile(mode="w", suffix=".json") as f:
        json.dump(changes, f); f.flush()
        az("webapp","config","appsettings","set","-g",GROUP,"-n",APP,"--settings","@"+f.name)

def sql(action, source, target="", expected=""):
    env = dict(os.environ, SOURCE_CONNECTION=source, TARGET_CONNECTION=target, EXPECTED_TARGET=expected)
    p = subprocess.run(["dotnet",TOOL,action],env=env,capture_output=True,text=True)
    if p.returncode:
        raise RuntimeError(p.stderr.strip()[:160])
    return p.stdout.strip().splitlines()[-1] if p.stdout.strip() else ""

def retry_read(fn):
    for i in range(12):
        try: return fn()
        except Exception:
            if i == 11: raise
            time.sleep(10)

def set_rule(server, address):
    az("sql","server","firewall-rule","create","-g",GROUP,"-s",server,"-n",RULE,
       "--start-ip-address",address,"--end-ip-address",address)

def check_public_app():
    for path in ("/","/health","/api/events"):
        start = time.monotonic()
        request = urllib.request.Request("https://"+APP+".azurewebsites.net"+path,
                                         headers={"Cache-Control":"no-cache"})
        with urllib.request.urlopen(request,timeout=90) as response:
            if response.status != 200:
                raise RuntimeError("Public HTTP status")
            if path == "/":
                if b"EventDesk" not in response.read(): raise RuntimeError("Public homepage")
            else:
                value = json.load(response)
                if path == "/health" and value.get("status") != "healthy": raise RuntimeError("Database health")
                if path == "/api/events" and not isinstance(value,list): raise RuntimeError("Catalogue")
        print(f"Public {path} returned 200 in {time.monotonic()-start:.2f} s",flush=True)

def restart_and_check():
    az("webapp","start","-g",GROUP,"-n",APP)
    retry_read(check_public_app)

def stop():
    az("webapp","stop","-g",GROUP,"-n",APP)
    def stopped():
        if az("webapp","show","-g",GROUP,"-n",APP)["state"]!="Stopped": raise RuntimeError("Wait for stop")
    retry_read(stopped)

def finish_return(free):
    current = settings()
    if current[LIVE] != free or not current.get("DeskEvaluation__Returned") or not current.get("DeskEvaluation__Activated"):
        raise RuntimeError("Missing verified switch to original database")
    restart_and_check()
    if az("appservice","plan","show","-g",GROUP,"-n",PLAN)["sku"]["name"] != "F1":
        az("webapp","config","set","-g",GROUP,"-n",APP,"--always-on","false")
        az("appservice","plan","update","-g",GROUP,"-n",PLAN,"--sku","F1")
    restart_and_check()
    if az("appservice","plan","show","-g",GROUP,"-n",PLAN)["sku"]["name"] != "F1":
        raise RuntimeError("Free plan check")
    # A retry can arrive after the paid DB was deleted and before the settings were cleared.
    dbs = az("sql","db","list","-g",GROUP,"-s",TEMP_SERVER)
    if any(db["name"] == TEMP_DB for db in dbs):
        az("sql","db","delete","-g",GROUP,"-s",TEMP_SERVER,"-n",TEMP_DB,"--yes")
    az("webapp","config","appsettings","delete","-g",GROUP,"-n",APP,
       "--setting-names",ORIGINAL,TEMPORARY,BASELINE,"DeskEvaluation__Activated","DeskEvaluation__Returned")
    restart_and_check()
    print("Return verified: F1, original SQL database, healthy endpoints, temporary database removed.")

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("action",choices=["check","return"])
    action=parser.parse_args().action
    if action=="return" and dt.datetime.now(dt.timezone.utc)<END:
        raise RuntimeError("Evaluation period is still active")
    config=settings()
    if not config.get(ORIGINAL):
        if action=="check": raise RuntimeError("Return configuration is missing")
        print("No active evaluation"); return
    free, paid=config[ORIGINAL],config[TEMPORARY]
    if action=="return" and not config.get("DeskEvaluation__Activated"):
        raise RuntimeError("Missing verified activation")
    if FREE_SERVER+".database.windows.net" not in free.lower() or TEMP_SERVER+".database.windows.net" not in paid.lower():
        raise RuntimeError("Unexpected database host")
    if config[LIVE] not in (paid,free): raise RuntimeError("Unexpected active database")
    if action == "return" and config[LIVE] == free and config.get("DeskEvaluation__Returned"):
        finish_return(free)
        return
    if action == "check": retry_read(check_public_app)
    runner=str(ipaddress.IPv4Address(urllib.request.urlopen("https://api.ipify.org",timeout=20).read().decode().strip()))
    touched=[]
    try:
        for server in (FREE_SERVER,TEMP_SERVER):
            set_rule(server,runner); touched.append(server)
        # Fail before any service interruption if either database cannot be read.
        free_hash=retry_read(lambda:sql("digest",free))
        paid_hash=retry_read(lambda:sql("digest",paid))
        if action=="check":
            print("Both database connections, expected schema and temporary firewall access verified.")
            return
        if config[LIVE]==paid:
            if free_hash not in (config[BASELINE],paid_hash): raise RuntimeError("Original data changed independently")
            try:
                stop()
                result=sql("copy",paid,free,config[BASELINE])
                if result!=sql("digest",free): raise RuntimeError("Copy verification")
                set_settings({LIVE:free,"DeskEvaluation__Returned":result})
            finally:
                restart_and_check()
        finish_return(free)
    finally:
        for server in touched:
            set_rule(server,"192.0.2.1")

if __name__=="__main__": main()
