alter table gineco_privado.alias_cuenta
    add column exequatur_visible text check (length(exequatur_visible) between 1 and 40),
    add column nombre text check (length(nombre) between 1 and 300);

create table gineco_privado.alias_cuenta_anterior (
    exequatur text primary key check (length(exequatur) between 1 and 40),
    correo text not null references gineco_privado.alias_cuenta(correo)
);
create index alias_cuenta_anterior_correo on gineco_privado.alias_cuenta_anterior(correo);
alter table gineco_privado.alias_cuenta_anterior enable row level security;
revoke all on gineco_privado.alias_cuenta_anterior from public, anon, authenticated;
grant select, insert, delete on gineco_privado.alias_cuenta_anterior to service_role;
grant update(exequatur, exequatur_visible, nombre) on gineco_privado.alias_cuenta to service_role;

create or replace function public.gineco_alias_cuenta(identificador text, reservar boolean) returns text
language plpgsql security invoker set search_path = '' as $$
begin
    if reservar then
        perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext('gineco:alias_cuenta'));
        insert into gineco_privado.alias_cuenta(exequatur)
        select identificador
        where not exists (select 1 from gineco_privado.alias_cuenta_anterior where exequatur = identificador)
        on conflict do nothing;
    end if;
    return (select correo from gineco_privado.alias_cuenta where exequatur = identificador);
end $$;

create function gineco_privado.datos_cuentas(alias_correo text) returns setof jsonb
language sql stable security definer set search_path = '' as $$
    select jsonb_build_object(
        'exequatur', coalesce(a.exequatur_visible, u.raw_app_meta_data #>> '{gineco,exequatur}'),
        'nombre', coalesce(a.nombre, u.raw_app_meta_data #>> '{gineco,nombre}'),
        'administrador', u.raw_app_meta_data #> '{gineco,administrador}',
        'exequaturesAnteriores', coalesce(
            (select jsonb_agg(h.exequatur order by h.exequatur)
             from gineco_privado.alias_cuenta_anterior h where h.correo = a.correo), '[]'::jsonb)
    )
    from gineco_privado.alias_cuenta a
    join auth.users u on u.email = a.correo
    where (alias_correo is null or a.correo = alias_correo)
      and jsonb_typeof(u.raw_app_meta_data #> '{gineco,administrador}') = 'boolean'
      and length(u.raw_app_meta_data #>> '{gineco,exequatur}') between 1 and 40
      and length(u.raw_app_meta_data #>> '{gineco,nombre}') between 1 and 300
    order by coalesce(a.nombre, u.raw_app_meta_data #>> '{gineco,nombre}'), a.exequatur
$$;

create function public.gineco_datos_cuenta(alias_correo text) returns jsonb
language sql stable security invoker set search_path = '' as $$
    select datos from gineco_privado.datos_cuentas(alias_correo) as datos
    where alias_correo is not null
$$;

create function public.gineco_listar_cuentas() returns jsonb
language sql stable security invoker set search_path = '' as $$
    select coalesce(jsonb_agg(datos order by datos->>'nombre', datos->>'exequatur'), '[]'::jsonb)
    from gineco_privado.datos_cuentas(null) as datos
$$;

create function public.gineco_editar_datos_cuenta(actual text, nuevo text, visible text, nuevo_nombre text)
returns integer language plpgsql security invoker set search_path = '' as $$
declare
    titular text;
begin
    if nullif(actual, '') is null
        or nullif(trim(visible), '') is null or length(visible) > 40
        or nuevo is distinct from translate(trim(visible), 'ABCDEFGHIJKLMNOPQRSTUVWXYZ', 'abcdefghijklmnopqrstuvwxyz')
        or nullif(trim(nuevo_nombre), '') is null or length(nuevo_nombre) > 300 then
        return 400;
    end if;
    perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext('gineco:alias_cuenta'));
    select correo into titular from gineco_privado.alias_cuenta where exequatur = actual;
    if gineco_privado.usuario_de_alias(titular) is null then return 404; end if;
    if exists (select 1 from gineco_privado.alias_cuenta where exequatur = nuevo and correo <> titular)
        or exists (select 1 from gineco_privado.alias_cuenta_anterior where exequatur = nuevo and correo <> titular) then
        return 409;
    end if;
    if actual <> nuevo then
        insert into gineco_privado.alias_cuenta_anterior(exequatur, correo) values (actual, titular) on conflict do nothing;
        delete from gineco_privado.alias_cuenta_anterior where exequatur = nuevo and correo = titular;
    end if;
    update gineco_privado.alias_cuenta set exequatur = nuevo, exequatur_visible = visible, nombre = nuevo_nombre
    where correo = titular;
    return 200;
end $$;

revoke all on function gineco_privado.datos_cuentas(text), public.gineco_datos_cuenta(text),
    public.gineco_listar_cuentas(), public.gineco_editar_datos_cuenta(text,text,text,text)
    from public, anon, authenticated;
grant execute on function gineco_privado.datos_cuentas(text), public.gineco_datos_cuenta(text),
    public.gineco_listar_cuentas(), public.gineco_editar_datos_cuenta(text,text,text,text) to service_role;
