from collections.abc import Generator

from sqlalchemy import create_engine, event
from sqlalchemy.orm import Session, sessionmaker

from app.core.config import get_settings


engine = create_engine(
    get_settings().database_url,
    pool_pre_ping=True,
    pool_recycle=1800,
    pool_size=5,
    max_overflow=5,
    connect_args={'connect_timeout':get_settings().db_connect_timeout,
                  'read_timeout':get_settings().db_read_timeout},
)
SessionLocal = sessionmaker(bind=engine, autocommit=False, autoflush=False)


@event.listens_for(engine,'connect')
def make_source_connection_readonly(dbapi_connection, connection_record):
    """All clinical-source sessions read only; audit writes use a separate SQLite connection."""
    with dbapi_connection.cursor() as cursor:
        cursor.execute('SET SESSION TRANSACTION READ ONLY')


def get_db() -> Generator[Session, None, None]:
    db = SessionLocal()
    try:
        yield db
    finally:
        db.close()

